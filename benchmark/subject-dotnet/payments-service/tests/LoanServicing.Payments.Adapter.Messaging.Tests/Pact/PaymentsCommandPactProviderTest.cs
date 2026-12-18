using System.Text.Json.Nodes;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;
using PactNet;
using PactNet.Verifier;
using Xunit.Abstractions;

namespace LoanServicing.Payments.Adapter.Messaging.Tests.Pact;

/// <summary>
/// Provider side of the committed pact <c>contracts/pact/loan-service-payments-service-messages.json</c>
/// (consumer loan-service). Does what the Java <c>PaymentsMessagingBase</c> did: the trigger drives the real chain,
/// envelope builder, outbox, relay and a recording producer, and the verifier compares what was sent.
/// </summary>
public sealed class PaymentsCommandPactProviderTest(ITestOutputHelper output)
{
    private static readonly Guid Loan = Guid.Parse("0192f3a0-0000-7000-8000-000000000001");
    private static readonly Guid Saga = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Command = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Payment = Guid.Parse("33333333-3333-4333-8333-333333333333");

    /// <summary>The trigger of <c>applyPaymentToLoan</c>: returns the envelope with the record's topic and key as metadata.</summary>
    private static (JsonNode Envelope, Dictionary<string, string> Metadata) ApplyPaymentToLoan()
    {
        var command = new ISagaMessages.ApplyPaymentToLoan(new SagaId(Saga), new CommandId(Command),
            new PaymentId(Payment), new LoanId(Loan), new Money(150.00m, Currency.GetInstance("EUR")),
            new DateOnly(2030, 1, 15));
        var now = new DateTimeOffset(2030, 1, 15, 10, 0, 0, TimeSpan.Zero);
        var outbox = new InMemoryOutbox();
        outbox.Add(new PaymentsEnvelopes().ApplyPaymentToLoan(command, now), now);
        var kafka = new RecordingProducer();

        new OutboxRelay(outbox, kafka.Producer, TimeSpan.FromSeconds(5), NullLogger<OutboxRelay>.Instance).Poll();

        var (topic, message) = kafka.Sent.Single(s => s.Topic == KafkaTopics.LoanCommands);
        var metadata = message.Headers.ToDictionary(h => h.Key, h => System.Text.Encoding.UTF8.GetString(h.GetValueBytes()));
        metadata["kafka_topic"] = topic;
        metadata["kafka_messageKey"] = message.Key;
        return (JsonNode.Parse(message.Value)!, metadata);
    }

    [Fact]
    public void PaymentsServiceHonoursTheApplyPaymentToLoanContract()
    {
        var pact = new FileInfo(Path.Combine(Contracts.Directory, "pact", "loan-service-payments-service-messages.json"));

        using var verifier = new PactVerifier("payments-service", new PactVerifierConfig
        {
            LogLevel = PactLogLevel.Information,
            Outputters = [new XunitOutput(output)],
        });

        verifier
            .WithMessages(scenarios => scenarios.Add("applyPaymentToLoan", builder =>
            {
                var (envelope, metadata) = ApplyPaymentToLoan();
                builder.WithMetadata(metadata).WithContent(() => envelope);
            }))
            .WithFileSource(pact)
            .Verify();
    }

    private sealed class XunitOutput(ITestOutputHelper output) : PactNet.Infrastructure.Outputters.IOutput
    {
        public void WriteLine(string line) => output.WriteLine(line);
    }
}
