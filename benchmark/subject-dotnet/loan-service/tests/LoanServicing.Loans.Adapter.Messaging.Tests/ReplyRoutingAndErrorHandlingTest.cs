using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Json.Schema;
using LoanServicing.Loans.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.Loans.Adapter.Messaging.Tests;

public sealed class ReplyRoutingAndErrorHandlingTest
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private readonly EventEnvelopeSerializer _envelopes = new();

    private readonly ApplyPaymentToLoanMessage _command = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid().ToString(), "150", "EUR", new DateOnly(2030, 1, 15));

    private static string MessagesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"),
            "contracts", "messages");
    }

    [Fact]
    public void RepliesGoToTheRepliesTopicAndEventsToTheEventsTopic()
    {
        var outbox = new InMemoryOutbox();
        var loan = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        outbox.Add(loan, "loan.PaymentApplied.v1", $"{{\"loanId\":\"{loan}\"}}", now);
        outbox.Add(loan, "loan.PaymentAppliedToLoan.v1", "{}", now.AddMilliseconds(1));
        outbox.Add(loan, "loan.PaymentRejectedByLoan.v1", "{}", now.AddMilliseconds(2));
        outbox.Add(loan, "loan.LoanPaidInFull.v1", $"{{\"loanId\":\"{loan}\"}}", now.AddMilliseconds(3));
        var kafka = new RecordingProducer();

        new OutboxRelay(outbox, _envelopes, kafka.Producer, TimeSpan.FromSeconds(5), NullLogger<OutboxRelay>.Instance)
            .Poll();

        kafka.Sent.Select(s => s.Topic).Should()
            .Equal("loan.events.v1", "loan.replies.v1", "loan.replies.v1", "loan.events.v1");
        kafka.Sent.Should().AllSatisfy(s => s.Message.Key.Should().Be(loan.ToString()));
    }

    [Fact]
    public void ReplyEnvelopesValidateAgainstTheirSchemas()
    {
        var result = new PaymentApplication(new PaymentId(Guid.NewGuid()), new Money(100m, Eur), new Money(50m, Eur), []);
        Validate("loan.PaymentAppliedToLoan.v1", LoanReplies.Applied(_command, result, new DateOnly(2030, 1, 15)));
        foreach (var reason in Enum.GetValues<LoanReplies.Reason>())
        {
            Validate("loan.PaymentRejectedByLoan.v1", LoanReplies.Rejected(_command, reason));
        }
    }

    private void Validate(string type, string data)
    {
        var json = _envelopes.Envelope(Guid.NewGuid(), type, Guid.NewGuid(),
            new DateTimeOffset(2030, 1, 15, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_560), data);
        var schema = JsonSchema.FromText(File.ReadAllText(
            Path.Combine(MessagesDirectory(), type["loan.".Length..] + ".json")));

        var result = schema.Evaluate(JsonSerializer.SerializeToElement(JsonNode.Parse(json)),
            new EvaluationOptions { OutputFormat = OutputFormat.List });

        result.IsValid.Should().BeTrue($"{type}: {json}");
    }

    [Fact]
    public void FailuresAreRetriedWithExponentialBackoffFromOneToThirtySecondsThenDeadLettered()
    {
        KafkaErrorHandling.BackOffIntervals().Should().Equal(
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8),
            TimeSpan.FromSeconds(16));
        KafkaErrorHandling.MaxIntervalMs.Should().Be(30_000);
        KafkaTopics.DeadLetter("loan.commands.v1").Should().Be("loan.commands.v1.dlt");
    }

    [Fact]
    public void MalformedMessagesAreNotRetried()
    {
        KafkaErrorHandling.IsRetryable(new MalformedMessageException("bad")).Should().BeFalse();
        KafkaErrorHandling.IsRetryable(new InvalidOperationException("transient")).Should().BeTrue();
    }
}
