using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>
/// The service on a real random port (Kestrel) against the shared test database, with messaging and the saga timers off
/// unless a test turns them on, like <c>@SpringBootTest(webEnvironment = RANDOM_PORT)</c> with the test properties file.
/// </summary>
internal sealed class PaymentsServiceFactory : WebApplicationFactory<PaymentsServiceApplication>
{
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly Action<IServiceCollection>? _services;

    internal PaymentsServiceFactory(IReadOnlyDictionary<string, string>? settings = null, Action<IServiceCollection>? services = null)
    {
        _settings = settings ?? new Dictionary<string, string>();
        _services = services;
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("DATABASE_URL", TestPostgres.Url);
        builder.UseSetting("payments.messaging.enabled", "false");
        builder.UseSetting("payments.sagas.scheduling.enabled", "false");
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
