using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;

namespace LoanServicing.PaymentsAdapterWeb.Tests;

/// <summary>
/// The generated producer tests of ADR-0025: each interaction of the checked-in pact is replayed against the web
/// adapter. One test per interaction, as Spring Cloud Contract generated one per contract file.
/// </summary>
public sealed class PaymentsHttpPactVerificationTests : PaymentsHttpContractBase
{
    private static readonly string PactFile =
        Path.Combine(AppContext.BaseDirectory, "pacts", "payments-client-payments-service.json");

    private void Verify(string interaction)
    {
        var config = new PactVerifierConfig { Outputters = new List<IOutput> { new ConsoleOutput() } };
        new PactVerifier("payments-service", config)
            .WithHttpEndpoint(new Uri(BaseUrl))
            .WithFileSource(new FileInfo(PactFile))
            .WithFilter(interaction)
            .Verify();
    }

    [Fact]
    public void validate_post_payment_accepted() => Verify("post_payment_accepted");

    [Fact]
    public void validate_post_payment_negative_amount() => Verify("post_payment_negative_amount");

    [Fact]
    public void validate_get_payment_completed() => Verify("get_payment_completed");

    [Fact]
    public void validate_get_payment_not_found() => Verify("get_payment_not_found");
}
