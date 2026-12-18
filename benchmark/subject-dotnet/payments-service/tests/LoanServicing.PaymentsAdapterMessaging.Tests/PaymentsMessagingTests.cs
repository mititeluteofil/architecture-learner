using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using static LoanServicing.PaymentsApplication.Port.Out.IOutboxStore;

namespace LoanServicing.PaymentsAdapterMessaging.Tests;

/// <summary>Envelope, topic routing and message parsing, without a broker.</summary>
public class PaymentsMessagingTests
{
    // ---- envelope ----

    [Fact]
    public void the_envelope_carries_the_outbox_row_id_and_the_payments_source()
    {
        var id = Guid.NewGuid();
        var loan = Guid.NewGuid();
        var row = new OutboxMessage(id, "payment", loan, "payments.PaymentCompleted.v1", "{\"paymentId\":\"x\"}",
            DateTimeOffset.Parse("2030-01-10T10:00:00Z"), 0);

        JsonNode envelope = JsonNode.Parse(new EventEnvelopeSerializer().Serialize(row))!;

        envelope["id"]!.GetValue<string>().Should().Be(id.ToString());
        envelope["type"]!.GetValue<string>().Should().Be("payments.PaymentCompleted.v1");
        envelope["source"]!.GetValue<string>().Should().Be("/payments-service");
        envelope["subject"]!.GetValue<string>().Should().Be(loan.ToString());
        envelope["dataschema"]!.GetValue<string>().Should().EndWith("/events/payments/PaymentCompleted.v1.json");
        envelope["data"]!["paymentId"]!.GetValue<string>().Should().Be("x");
    }

    // ---- routing ----

    [Fact]
    public void the_saga_command_goes_to_the_loan_and_everything_else_is_a_payment_event()
    {
        KafkaTopics.TopicFor("payments.ApplyPaymentToLoan.v1").Should().Be("loan.commands.v1");
        foreach (string type in new[] { "payments.RefundRequested.v1", "payments.PaymentCompleted.v1", "payments.PaymentRefunded.v1" })
        {
            KafkaTopics.TopicFor(type).Should().Be("payment.events.v1");
        }
    }

    private sealed class LambdaSender(Action<string, string, string> send) : IEventSender
    {
        public void Send(string topic, string key, string value) => send(topic, key, value);
    }

    private sealed class Recorder(List<Guid> published) : IOutcomes
    {
        public void Published(Guid messageId) => published.Add(messageId);

        public void Failed(Guid messageId) => throw new InvalidOperationException("send should work");
    }

    [Fact]
    public void the_relay_sends_each_row_to_its_topic_keyed_by_the_loan()
    {
        var sent = new List<(string Topic, string Key)>();
        var relay = new OutboxRelay(null!, new LambdaSender((topic, key, _) => sent.Add((topic, key))),
            new EventEnvelopeSerializer(), message => KafkaTopics.TopicFor(message.EventType));
        var loan = Guid.NewGuid();
        var batch = new List<OutboxMessage>
        {
            new(Guid.NewGuid(), "payment", loan, "payments.ApplyPaymentToLoan.v1", "{}", DateTimeOffset.UtcNow, 0),
            new(Guid.NewGuid(), "payment", loan, "payments.PaymentCompleted.v1", "{}", DateTimeOffset.UtcNow, 0),
        };
        var published = new List<Guid>();

        relay.SendBatch(batch, new Recorder(published));

        sent.Select(s => s.Topic).Should().Equal("loan.commands.v1", "payment.events.v1");
        sent.Select(s => s.Key).Should().OnlyContain(k => k == loan.ToString());
        published.Should().HaveCount(2);
    }

    // ---- replies ----

    private static string Reply(string type, string data) =>
        "{\"id\":\"" + new Guid(MD5.HashData(Encoding.UTF8.GetBytes(data))) + "\",\"type\":\"" + type
        + "\",\"source\":\"/loan-service\",\"data\":" + data + "}";

    private static string Ids() =>
        $"\"sagaId\":\"{Guid.NewGuid()}\",\"commandId\":\"{Guid.NewGuid()}\",\"paymentId\":\"{Guid.NewGuid()}\",\"loanId\":\"{Guid.NewGuid()}\"";

    private sealed class ReplyRecorder(List<IHandleLoanReply.Reply> seen) : IHandleLoanReply
    {
        public void Handle(IHandleLoanReply.Reply reply) => seen.Add(reply);
    }

    private sealed class EventRecorder(List<IHandleLoanEvent.Command> seen) : IHandleLoanEvent
    {
        public void Handle(IHandleLoanEvent.Command command) => seen.Add(command);
    }

    [Fact]
    public void an_applied_reply_is_parsed_with_its_envelope_id_as_the_inbox_key()
    {
        var seen = new List<IHandleLoanReply.Reply>();
        var listener = new LoanRepliesListener(new ReplyRecorder(seen));
        string message = Reply("loan.PaymentAppliedToLoan.v1", "{" + Ids() + ",\"applied\":{\"amount\":\"80.00\","
            + "\"currency\":\"EUR\"},\"excess\":{\"amount\":\"20.00\",\"currency\":\"EUR\"}}");

        listener.OnMessage(message);

        var applied = seen.Should().ContainSingle().Which.Should().BeOfType<IHandleLoanReply.Applied>().Subject;
        applied.AppliedAmount.Amount.Should().Be(80.00m);
        applied.Excess.Amount.Should().Be(20.00m);
        applied.MessageId.Should().NotBe(applied.CommandId);
    }

    [Fact]
    public void a_rejected_reply_is_parsed()
    {
        var seen = new List<IHandleLoanReply.Reply>();

        new LoanRepliesListener(new ReplyRecorder(seen)).OnMessage(
            Reply("loan.PaymentRejectedByLoan.v1", "{" + Ids() + ",\"reason\":\"CURRENCY_MISMATCH\"}"));

        seen.Should().ContainSingle().Which.Should().BeOfType<IHandleLoanReply.Rejected>()
            .Which.Reason.Should().Be(RejectionReason.CURRENCY_MISMATCH);
    }

    [Fact]
    public void unknown_reply_types_are_ignored_and_broken_ones_are_malformed()
    {
        var seen = new List<IHandleLoanReply.Reply>();
        var listener = new LoanRepliesListener(new ReplyRecorder(seen));

        listener.OnMessage(Reply("loan.SomethingElse.v1", "{}"));
        seen.Should().BeEmpty();
        FluentActions.Invoking(() => listener.OnMessage("not json")).Should().Throw<MalformedMessage>();
        FluentActions.Invoking(() => listener.OnMessage(Reply("loan.PaymentRejectedByLoan.v1",
            "{" + Ids() + ",\"reason\":\"BECAUSE\"}"))).Should().Throw<MalformedMessage>();
        FluentActions.Invoking(() => listener.OnMessage(Reply("loan.PaymentAppliedToLoan.v1", "{}")))
            .Should().Throw<MalformedMessage>();
        seen.Should().BeEmpty();
    }

    // ---- loan events ----

    [Fact]
    public void lifecycle_events_become_state_updates_and_others_are_skipped()
    {
        var seen = new List<IHandleLoanEvent.Command>();
        var listener = new LoanEventsListener(new EventRecorder(seen));
        var loan = Guid.NewGuid();

        listener.OnMessage(Reply("loan.LoanOriginated.v1", "{\"loanId\":\"" + loan
            + "\",\"principal\":{\"amount\":\"1000.00\",\"currency\":\"EUR\"}}"));
        listener.OnMessage(Reply("loan.LoanActivated.v1", "{\"loanId\":\"" + loan + "\"}"));
        listener.OnMessage(Reply("loan.PaymentApplied.v1", "{\"loanId\":\"" + loan + "\"}"));
        listener.OnMessage(Reply("loan.LoanCured.v1", "{\"loanId\":\"" + loan + "\"}"));

        seen.Select(c => c.State).Should().Equal("DRAFT", "ACTIVE", "ACTIVE");
        seen[0].Currency.Should().Be(Currency.GetInstance("EUR"));
        seen[1].Currency.Should().BeNull();
    }

    [Fact]
    public void a_broken_loan_event_is_malformed()
    {
        var listener = new LoanEventsListener(new EventRecorder([]));

        FluentActions.Invoking(() => listener.OnMessage(Reply("loan.LoanOriginated.v1", "{\"loanId\":\"x\"}")))
            .Should().Throw<MalformedMessage>();
    }
}
