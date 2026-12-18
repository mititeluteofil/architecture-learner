using System.Text.Json;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using Json.Schema;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.Payments.Adapter.Messaging.Tests;

public sealed class PaymentsMessagingTest
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly DateTimeOffset Now = new DateTimeOffset(2030, 1, 15, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_560);
    private static readonly DateOnly Day = new(2030, 1, 15);

    private readonly PaymentsEnvelopes _envelopes = new();
    private readonly LoanId _loan = new(Guid.NewGuid());
    private readonly PaymentId _payment = PaymentId.NewId();

    private static Money EurOf(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static void AssertValid(string json, string schemaPath)
    {
        var envelope = JsonNode.Parse(json)!;
        envelope["dataschema"]!.GetValue<string>().Should().Be("contracts/" + schemaPath);
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(Contracts.Directory, schemaPath)));
        var result = schema.Evaluate(JsonSerializer.SerializeToElement(envelope),
            new EvaluationOptions { OutputFormat = OutputFormat.List });
        result.IsValid.Should().BeTrue($"{schemaPath}: {json}");
    }

    // ---- what payments-service sends -----------------------------------------------------------------------

    [Fact]
    public void TheCommandEnvelopeUsesTheCommandIdAsItsIdAndMatchesItsSchema()
    {
        var command = new ISagaMessages.ApplyPaymentToLoan(SagaId.NewId(), CommandId.NewId(), _payment, _loan,
            EurOf("150.00"), Day);

        var outgoing = _envelopes.ApplyPaymentToLoan(command, Now);

        outgoing.Topic.Should().Be("loan.commands.v1");
        outgoing.Key.Should().Be(_loan.ToString());
        JsonNode.Parse(outgoing.EnvelopeJson)!["id"]!.GetValue<string>().Should().Be(command.CommandId.ToString());
        AssertValid(outgoing.EnvelopeJson, "messages/ApplyPaymentToLoan.v1.json");
        _envelopes.ApplyPaymentToLoan(command, Now.AddSeconds(300)).EnvelopeJson
            .Should().Contain(command.CommandId.ToString(), "a resend keeps the id");
    }

    [Fact]
    public void EveryPaymentEventMatchesItsSchemaAndGoesToThePaymentEventsTopic()
    {
        List<PaymentEvent> events =
        [
            new PaymentCompleted(_payment, _loan, EurOf("150"), EurOf("100"), EurOf("50"), Day),
            new PaymentRefunded(_payment, _loan, EurOf("150"), RejectionReason.LOAN_CLOSED, Day),
            new RefundIssued(_payment, _loan, RefundId.NewId(), EurOf("50"), RefundCause.EXCESS, Day),
            new PaymentFailed(_payment, _loan, "no reply", Day),
        ];

        foreach (var paymentEvent in events)
        {
            var outgoing = _envelopes.Event(paymentEvent, Guid.NewGuid(), Now);

            outgoing.Topic.Should().Be("payment.events.v1");
            outgoing.Key.Should().Be(_loan.ToString());
            outgoing.Type.Should().Be("payment." + paymentEvent.GetType().Name + ".v1");
            AssertValid(outgoing.EnvelopeJson, "events/payment/" + paymentEvent.GetType().Name + ".v1.json");
        }

        Directory.GetFiles(Path.Combine(Contracts.Directory, "events", "payment")).Should().HaveCount(events.Count);
    }

    [Fact]
    public void TheRelaySendsEachRowToItsOwnTopicWithItsKey()
    {
        var outbox = new InMemoryOutbox();
        var kafka = new RecordingProducer();
        var command = new ISagaMessages.ApplyPaymentToLoan(SagaId.NewId(), CommandId.NewId(), _payment, _loan,
            EurOf("10"), Day);
        outbox.Add(_envelopes.ApplyPaymentToLoan(command, Now), Now);
        outbox.Add(_envelopes.Event(new PaymentFailed(_payment, _loan, "x", Day), Guid.NewGuid(), Now),
            Now.AddMilliseconds(1));

        new OutboxRelay(outbox, kafka.Producer, TimeSpan.FromSeconds(5), NullLogger<OutboxRelay>.Instance).Poll();

        kafka.Sent.Select(s => s.Topic).Should().Equal("loan.commands.v1", "payment.events.v1");
        kafka.Sent.Should().AllSatisfy(s => s.Message.Key.Should().Be(_loan.ToString()));
        outbox.Rows.Should().AllSatisfy(row => row.PublishedAt.Should().NotBeNull());
    }

    // ---- what payments-service receives --------------------------------------------------------------------

    private readonly HashSet<Guid> _inbox = [];
    private readonly List<IHandleLoanReply.Reply> _replies = [];
    private readonly List<IRecordLoanEvent.Notice> _notices = [];
    private readonly LoanReplyListener _replyListener;
    private readonly LoanEventListener _eventListener;

    public PaymentsMessagingTest()
    {
        var clock = TimeProvider.System;
        _replyListener = new LoanReplyListener(new FakeReplies(_replies), new FakeInbox(_inbox),
            new DirectTransaction(), clock, NullLogger<LoanReplyListener>.Instance);
        _eventListener = new LoanEventListener(new FakeEvents(_notices), new FakeInbox(_inbox),
            new DirectTransaction(), clock, NullLogger<LoanEventListener>.Instance);
    }

    private sealed class FakeReplies(List<IHandleLoanReply.Reply> replies) : IHandleLoanReply
    {
        public void Handle(IHandleLoanReply.Reply reply) => replies.Add(reply);
    }

    private sealed class FakeEvents(List<IRecordLoanEvent.Notice> notices) : IRecordLoanEvent
    {
        public void Record(IRecordLoanEvent.Notice notice) => notices.Add(notice);
    }

    private sealed class FakeInbox(HashSet<Guid> inbox) : IPaymentsInbox
    {
        public bool FirstDelivery(Guid messageId) => inbox.Add(messageId);
    }

    private sealed class DirectTransaction : ITransactionRunner
    {
        public void Execute(Action work) => work();
    }

    private string Reply(Guid id, string type, string data) =>
        $$"""
        {"id":"{{id}}","type":"{{type}}","source":"/loan-service","subject":"{{_loan}}","time":"2030-01-15T10:00:00Z",
         "dataschema":"x","data":{{data}}}
        """;

    private ConsumeResult<string, string> Record(string topic, string value) => new()
    {
        Topic = topic,
        Message = new Message<string, string> { Key = _loan.ToString(), Value = value },
    };

    [Fact]
    public void AnAppliedReplyIsHandedToTheSagaOnceEvenIfDeliveredTwice()
    {
        var saga = Guid.NewGuid();
        var command = Guid.NewGuid();
        var json = Reply(Guid.NewGuid(), "loan.PaymentAppliedToLoan.v1", $$"""
            {"sagaId":"{{saga}}","commandId":"{{command}}","paymentId":"{{_payment}}","loanId":"{{_loan}}",
             "applied":{"amount":"100","currency":"EUR"},"excess":{"amount":"50","currency":"EUR"},"on":"2030-01-15"}
            """);

        _replyListener.OnReply(Record("loan.replies.v1", json));
        _replyListener.OnReply(Record("loan.replies.v1", json));

        _replies.Should().ContainSingle().Which.Should().Be(new IHandleLoanReply.Applied(new SagaId(saga),
            new CommandId(command), EurOf("100"), EurOf("50")));
    }

    [Fact]
    public void ARejectedReplyCarriesItsReason()
    {
        var saga = Guid.NewGuid();
        var command = Guid.NewGuid();

        _replyListener.OnReply(Record("loan.replies.v1", Reply(Guid.NewGuid(), "loan.PaymentRejectedByLoan.v1",
            $$"""{"sagaId":"{{saga}}","commandId":"{{command}}","paymentId":"{{_payment}}","loanId":"{{_loan}}","reason":"NOT_FOUND"}""")));

        _replies.Should().ContainSingle().Which.Should().Be(new IHandleLoanReply.Rejected(new SagaId(saga),
            new CommandId(command), RejectionReason.NOT_FOUND));
    }

    [Fact]
    public void AReplyThatCannotBeReadIsMalformedAndLeavesNoInboxRow()
    {
        var nope = () => _replyListener.OnReply(Record("loan.replies.v1", "{nope"));
        var missing = () => _replyListener.OnReply(Record("loan.replies.v1", Reply(Guid.NewGuid(),
            "loan.PaymentRejectedByLoan.v1", $$"""{"sagaId":"{{Guid.NewGuid()}}"}""")));
        var unknownReason = () => _replyListener.OnReply(Record("loan.replies.v1", Reply(Guid.NewGuid(),
            "loan.PaymentRejectedByLoan.v1",
            $$"""{"sagaId":"{{Guid.NewGuid()}}","commandId":"{{Guid.NewGuid()}}","reason":"WHATEVER"}""")));

        nope.Should().Throw<MalformedMessageException>();
        missing.Should().Throw<MalformedMessageException>();
        unknownReason.Should().Throw<MalformedMessageException>();

        _replyListener.OnReply(Record("loan.replies.v1", Reply(Guid.NewGuid(), "loan.Other.v1", "{}")));

        _replies.Should().BeEmpty();
        _inbox.Should().BeEmpty();
    }

    [Fact]
    public void LoanEventsFillTheViewWithCurrencyAndStateAndNothingElse()
    {
        _eventListener.OnEvent(Record("loan.events.v1", Reply(Guid.NewGuid(), "loan.LoanOriginated.v1",
            $$$"""{"loanId":"{{{_loan}}}","principal":{"amount":"1000","currency":"USD"}}""")));
        _eventListener.OnEvent(Record("loan.events.v1", Reply(Guid.NewGuid(), "loan.LoanActivated.v1",
            $$"""{"loanId":"{{_loan}}","on":"2030-01-15"}""")));
        _eventListener.OnEvent(Record("loan.events.v1", Reply(Guid.NewGuid(), "loan.PaymentApplied.v1",
            $$"""{"loanId":"{{_loan}}"}""")));

        _notices.Should().HaveCount(2);
        _notices[0].Currency.Should().Be("USD");
        _notices[0].State.Should().Be("DRAFT");
        _notices[1].Currency.Should().BeNull();
        _notices[1].State.Should().Be("ACTIVE");
        _notices[1].LoanId.Should().Be(_loan);
        _notices[1].At.Should().Be(new DateTimeOffset(2030, 1, 15, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void EveryLoanEventTypeLeadsToTheStateTheLoanIsIn() =>
        LoanEventListener.StateAfter.Keys.Should().BeEquivalentTo("loan.LoanOriginated.v1", "loan.LoanActivated.v1",
            "loan.LoanDelinquent.v1", "loan.LoanCured.v1", "loan.LoanPaidInFull.v1", "loan.LoanClosed.v1");

    // ---- error handling ------------------------------------------------------------------------------------

    [Fact]
    public void FailuresAreRetriedWithExponentialBackoffFromOneToThirtySecondsThenDeadLettered()
    {
        KafkaErrorHandling.BackOffIntervals().Should().Equal(
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8),
            TimeSpan.FromSeconds(16));
        KafkaErrorHandling.MaxIntervalMs.Should().Be(30_000);
        KafkaTopics.DeadLetter("loan.replies.v1").Should().Be("loan.replies.v1.dlt");
        KafkaErrorHandling.IsRetryable(new MalformedMessageException("bad")).Should().BeFalse("not retryable");
        KafkaErrorHandling.IsRetryable(new InvalidOperationException("transient")).Should().BeTrue();
    }
}
