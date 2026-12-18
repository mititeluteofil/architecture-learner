using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;
using Xunit.Abstractions;

namespace LoanServicing.Payments.Adapter.Web.Tests.Pact;

/// <summary>Provider side of contracts/pact/system-tests-payments-service.json, verified against a running web adapter.</summary>
public sealed class PaymentsHttpPactProviderTest(ITestOutputHelper output) : PaymentsHttpBase
{
    [Fact]
    public void ProviderHonoursTheSystemTestsPact()
    {
        var pactFile = new FileInfo(Path.Combine(FindRepositoryRoot(), "contracts", "pact",
            "system-tests-payments-service.json"));
        Assert.True(pactFile.Exists, $"Missing {pactFile.FullName}");

        var config = new PactVerifierConfig { Outputters = [new XunitOutput(output)] };
        using var verifier = new PactVerifier("payments-service", config);
        verifier.WithHttpEndpoint(BaseUri)
            .WithFileSource(pactFile)
            .Verify();
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "contracts", "pact")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("contracts/pact not found above the test output");
    }

    private sealed class XunitOutput(ITestOutputHelper output) : IOutput
    {
        public void WriteLine(string line) => output.WriteLine(line);
    }
}
