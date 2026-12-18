using System.Text;
using System.Text.Json.Nodes;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;
using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;
using Xunit.Abstractions;

namespace LoanServicing.Loans.Adapter.Messaging.Tests.Pact;

/// <summary>
/// loan-service is the provider of <c>loan.replies.v1</c> (ADR-0023, ADR-0025). Each scenario drives the real chain
/// the Spring Cloud Contract base class <c>LoanMessagingBase</c> drove: command listener, outbox, relay, a recording
/// Kafka producer. What was sent (envelope as content, headers plus <c>kafka_topic</c> and <c>kafka_messageKey</c>
/// as metadata) is verified against the committed pact <c>contracts/pact/payments-service-loan-service-messages.json</c>.
/// </summary>
public sealed class LoanRepliesPactProviderTest(ITestOutputHelper output)
{
    private static readonly Guid Loan = Guid.Parse("0192f3a0-0000-7000-8000-000000000001");
    private static readonly Guid Saga = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Command = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Payment = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private sealed class StubApplyPayment(Func<IApplyPayment.Command, PaymentApplication> apply) : IApplyPayment
    {
        public PaymentApplication Apply(IApplyPayment.Command command) => apply(command);
    }

    private sealed class AlwaysFirst : ICommandInbox
    {
        public bool FirstDelivery(Guid messageId) => true;
    }

    private sealed class OutboxReplies(InMemoryOutbox outbox) : IReplyOutbox
    {
        public void Append(Guid aggregateId, string eventType, string payloadJson, string headersJson) =>
            outbox.Add(aggregateId, eventType, payloadJson, DateTimeOffset.UtcNow);
    }

    private sealed class WithoutTransaction : ITransactionRunner
    {
        public void Execute(Action work) => work();
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static string PactFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"),
            "contracts", "pact", "payments-service-loan-service-messages.json");
    }

    [Fact]
    public void LoanServiceHonoursTheRepliesPact()
    {
        using var verifier = new PactVerifier("loan-service", new PactVerifierConfig
        {
            Outputters = [new XunitOutput(output)],
        });

        verifier
            .WithMessages(scenarios =>
            {
                scenarios.Add("paymentAppliedToLoan", scenario =>
                {
                    var sent = DeliverCommand(_ => new PaymentApplication(new PaymentId(Payment),
                        new Money(100m, Eur), new Money(50m, Eur), []));
                    scenario.WithMetadata(sent.Metadata).WithContent(() => sent.Envelope);
                });
                scenarios.Add("paymentRejectedByLoan", scenario =>
                {
                    var sent = DeliverCommand(_ => throw new IllegalTransition("Closed", "Closed"));
                    scenario.WithMetadata(sent.Metadata).WithContent(() => sent.Envelope);
                });
            })
            .WithFileSource(new FileInfo(PactFile()))
            .Verify();
    }

    private sealed record Sent(JsonNode Envelope, Dictionary<string, string> Metadata);

    /// <summary>The envelope the relay sent, with the Kafka header and routing details as metadata.</summary>
    private static Sent DeliverCommand(Func<IApplyPayment.Command, PaymentApplication> apply)
    {
        var outbox = new InMemoryOutbox();
        var kafka = new RecordingProducer();
        var listener = new LoanCommandListener(new StubApplyPayment(apply), new AlwaysFirst(),
            new OutboxReplies(outbox), new WithoutTransaction(),
            new FixedTimeProvider(new DateTimeOffset(2030, 1, 15, 10, 0, 0, TimeSpan.Zero)),
            NullLogger<LoanCommandListener>.Instance);

        listener.Handle(new ApplyPaymentToLoanMessage(Command, Saga, Command, Payment, Loan.ToString(), "150.00",
            "EUR", new DateOnly(2030, 1, 15)));
        new OutboxRelay(outbox, new EventEnvelopeSerializer(), kafka.Producer, TimeSpan.FromSeconds(5),
            NullLogger<OutboxRelay>.Instance).Poll();

        var (topic, message) = kafka.Sent.Single();
        return new Sent(JsonNode.Parse(message.Value)!, new Dictionary<string, string>
        {
            ["ce_type"] = Encoding.UTF8.GetString(message.Headers.GetLastBytes("ce_type")),
            ["kafka_topic"] = topic,
            ["kafka_messageKey"] = message.Key,
        });
    }

    private sealed class XunitOutput(ITestOutputHelper output) : IOutput
    {
        public void WriteLine(string line) => output.WriteLine(line);
    }
}
