using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LoanServicing.Loans.Host.Tests;

/// <summary>The whole application on Kestrel with a random port (a RANDOM_PORT @SpringBootTest equivalent).</summary>
public sealed class LoanServiceFactory : WebApplicationFactory<Program>
{
    public LoanServiceFactory()
    {
        UseKestrel(0);
        StartServer();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("PORT", "0");
}
