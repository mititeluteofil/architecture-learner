using System.Text.Json;
using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;

namespace LoanServicing.PaymentsBootstrap.Tests.Contract;

/// <summary>
/// The producer test of <c>contracts/pact/loan-service-payments-service.json</c> (the counterpart of the test Spring Cloud
/// Contract generates from <c>PaymentsCommandContractBase</c>): a real payment through the use case, the database, the
/// outbox and the relay.
/// </summary>
public sealed class PaymentsCommandPactVerificationTests : PaymentsCommandContractBase
{
    private const string Pact = "loan-service-payments-service.json";

    [Fact]
    public void validate_apply_payment_to_loan()
    {
        const string interaction = "apply_payment_to_loan";
        new PactVerifier("payments-service", new PactVerifierConfig { Outputters = new List<IOutput> { new ConsoleOutput() } })
            .WithMessages(scenarios => scenarios.Add(interaction, builder => builder
                    .WithMetadata(new { topic = PactFiles.Topic(Pact, interaction) })
                    .WithContent(() =>
                    {
                        PaymentIsReceived();
                        return ReceiveCommand();
                    })),
                new JsonSerializerOptions { PropertyNamingPolicy = null })
            .WithFileSource(new FileInfo(PactFiles.Path(Pact)))
            .WithFilter(interaction)
            .Verify();
    }
}
