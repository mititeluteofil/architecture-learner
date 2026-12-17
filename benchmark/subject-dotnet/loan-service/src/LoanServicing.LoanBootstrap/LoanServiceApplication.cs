using System.Globalization;
using LoanServicing.LoanAdapterWeb;

namespace LoanServicing.LoanBootstrap;

public sealed class LoanServiceApplication
{
    private LoanServiceApplication()
    {
    }

    public static void Main(string[] args)
    {
        Create(args).Run();
    }

    /// <summary>Builds the application without starting it.</summary>
    public static WebApplication Create(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        // Runtime contract (ADR-0016): the HTTP port is PORT, 8080 when it is not set.
        builder.WebHost.UseUrls("http://*:" + ListenPort.Resolve(builder.Configuration["PORT"]).ToString(CultureInfo.InvariantCulture));
        builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
        builder.Services.AddLoanUseCases();
        builder.Services.AddHealthChecks()
            .AddCheck("liveness", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), [HealthEndpoints.Live])
            .AddCheck("readiness", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), [HealthEndpoints.Ready]);

        WebApplication app = builder.Build();
        app.UseLoanWebAdapter(HealthEndpoints.Map);
        return app;
    }
}

/// <summary>The <c>PORT</c> of the runtime contract (ADR-0016).</summary>
public static class ListenPort
{
    public const int Default = 8080;

    /// <summary>The port in <paramref name="value"/>; <see cref="Default"/> when it is null or empty. Anything else that is not a port is an error.</summary>
    public static int Resolve(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return Default;
        }

        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port <= 65535)
        {
            return port;
        }

        throw new ArgumentException("PORT must be a number from 0 to 65535 but was '" + value + "'");
    }
}
