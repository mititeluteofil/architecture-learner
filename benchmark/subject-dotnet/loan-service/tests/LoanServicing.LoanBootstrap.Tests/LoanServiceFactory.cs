using LoanServicing.LoanBootstrap;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// The service on a real random port (Kestrel) against the shared test database, with messaging off unless a test turns it
/// on, like <c>@SpringBootTest(webEnvironment = RANDOM_PORT)</c> with the test <c>application.properties</c>.
/// </summary>
internal sealed class LoanServiceFactory : WebApplicationFactory<LoanServiceApplication>
{
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly Action<IServiceCollection>? _services;

    internal LoanServiceFactory(IReadOnlyDictionary<string, string>? settings = null, Action<IServiceCollection>? services = null)
    {
        _settings = settings ?? new Dictionary<string, string>();
        _services = services;
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("DATABASE_URL", TestPostgres.Url);
        builder.UseSetting("loan.messaging.enabled", "false");
        foreach ((string key, string value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        if (_services is not null)
        {
            builder.ConfigureTestServices(_services);
        }
    }
}
