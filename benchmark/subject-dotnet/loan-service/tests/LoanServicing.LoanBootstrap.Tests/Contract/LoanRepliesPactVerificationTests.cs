using System.Text.Json;
using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;

namespace LoanServicing.LoanBootstrap.Tests.Contract;

/// <summary>
/// The producer tests of <c>contracts/pact/payments-service-loan-service.json</c> (the counterpart of the tests Spring Cloud
/// Contract generates from <c>LoanRepliesContractBase</c>): one test per interaction, each a real command through the use case,
/// the database, the outbox and the relay.
/// </summary>
public sealed class LoanRepliesPactVerificationTests : LoanRepliesContractBase
{
    private const string Pact = "payments-service-loan-service.json";

    private void Verify(string interaction, Action trigger)
    {
        new PactVerifier("loan-service", new PactVerifierConfig { Outputters = new List<IOutput> { new ConsoleOutput() } })
            .WithMessages(scenarios => scenarios.Add(interaction, builder => builder
                    .WithMetadata(new { topic = PactFiles.Topic(Pact, interaction) })
                    .WithContent(() =>
                    {
                        trigger();
                        return ReceiveReply();
                    })),
                new JsonSerializerOptions { PropertyNamingPolicy = null })
            .WithFileSource(new FileInfo(PactFiles.Path(Pact)))
            .WithFilter(interaction)
            .Verify();
    }

    [Fact]
    public void validate_payment_applied_to_loan() => Verify("payment_applied_to_loan", PaymentIsAppliedWithExcess);

    [Fact]
    public void validate_payment_rejected_by_loan() => Verify("payment_rejected_by_loan", PaymentIsRejected);
}
