using System.Globalization;
using LoanServicing.PaymentsAdapterWeb;
using Microsoft.Extensions.Configuration.Json;

namespace LoanServicing.PaymentsBootstrap;

public sealed class PaymentsServiceApplication
{
    /// <summary>
    /// The settings live in <c>payments-service.json</c>, not <c>appsettings.json</c> (the analogue of
    /// <c>spring.config.name=payments-service</c>), so that this service and loan-service can share one output folder
    /// in the two-service system test without shadowing each other's file.
    /// </summary>
    public const string ConfigName = "payments-service";

    private PaymentsServiceApplication()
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
        UseServiceSettingsFile(builder);
        // Runtime contract (ADR-0016): the HTTP port is PORT, 8081 when it is not set.
        builder.WebHost.UseUrls("http://*:" + ListenPort.Resolve(builder.Configuration["PORT"]).ToString(CultureInfo.InvariantCulture));
        builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
        builder.Services.AddPaymentsUseCases();
        builder.Services.AddHealthChecks()
            .AddCheck("liveness", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), [HealthEndpoints.Live])
            .AddCheck("readiness", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), [HealthEndpoints.Ready]);

        WebApplication app = builder.Build();
        app.UsePaymentsWebAdapter(HealthEndpoints.Map);
        return app;
    }

    /// <summary>Replaces the default <c>appsettings*.json</c> sources by <c>payments-service.json</c>, in the same place in the order.</summary>
    private static void UseServiceSettingsFile(WebApplicationBuilder builder)
    {
        IList<Microsoft.Extensions.Configuration.IConfigurationSource> sources = ((Microsoft.Extensions.Configuration.IConfigurationBuilder)builder.Configuration).Sources;
        int at = -1;
        for (int i = sources.Count - 1; i >= 0; i--)
        {
            if (sources[i] is JsonConfigurationSource { Path: { } path } && path.StartsWith("appsettings", StringComparison.Ordinal))
            {
                sources.RemoveAt(i);
                at = i;
            }
        }

        var settings = new JsonConfigurationSource
        {
            Path = ConfigName + ".json",
            Optional = true,
            ReloadOnChange = false,
            FileProvider = builder.Environment.ContentRootFileProvider,
        };
        if (at < 0 || at > sources.Count)
        {
            at = sources.Count;
        }

        sources.Insert(at, settings);
    }
}

/// <summary>The <c>PORT</c> of the runtime contract (ADR-0016).</summary>
public static class ListenPort
{
    public const int Default = 8081;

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
