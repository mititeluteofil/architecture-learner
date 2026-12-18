using LoanServicing.PaymentsService.Adapter.Messaging;
using LoanServicing.PaymentsService.Adapter.Persistence;
using LoanServicing.PaymentsService.Adapter.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Hosting;

namespace LoanServicing.PaymentsService.Bootstrap;

public static class PaymentsServiceApplication
{
    public const string DefaultPort = "8080";

    /// <summary>
    /// Payments reads <c>payments.json</c>, not <c>appsettings.json</c>: the system test runs this service and
    /// loan-service in one process, and two <c>appsettings.json</c> files in one output folder would collide.
    /// </summary>
    public const string ConfigName = "payments";

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(PaymentsServiceApplication).Assembly.GetName().Name,
        });
        UseConfigName(builder.Configuration, builder.Environment);
        // infra/CONTRACT.md: the port comes from PORT.
        builder.WebHost.UseUrls($"http://+:{HttpPort(builder.Configuration)}");
        builder.Services.AddPaymentsService(builder.Configuration);
        builder.Services.AddPaymentsMessaging(builder.Configuration);
        builder.Services.AddPaymentsWebAdapter();
        builder.Services.AddPaymentsHealthChecks();

        var app = builder.Build();
        // ADR-0018: deployed environments migrate with a one-off container or Job; only the Local profile turns this on.
        if (app.Configuration.GetValue<bool>("Payments:Migrations:Enabled"))
        {
            PaymentsMigrations.Apply(
                DatabaseUrl.ConnectionString(app.Configuration),
                app.Configuration["Payments:Migrations:Location"]
                    ?? throw new InvalidOperationException("Payments:Migrations:Location is not set"));
        }

        app.MapPaymentsWebAdapter();
        app.MapPaymentsHealthEndpoints();
        return app;
    }

    /// <summary><c>PORT</c> (environment variable or <c>--PORT=</c>), 8080 when unset; .NET config has no <c>${PORT:8080}</c> placeholder.</summary>
    public static string HttpPort(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration["PORT"]) ? DefaultPort : configuration["PORT"]!;

    /// <summary>
    /// Counterpart of <c>spring.config.name=payments</c>: replaces the default <c>appsettings*.json</c> sources, in the
    /// same place of the order, with <c>payments.json</c> and <c>payments.{Environment}.json</c>.
    /// </summary>
    private static void UseConfigName(IConfigurationManager configuration, IHostEnvironment environment)
    {
        var sources = configuration.Sources;
        var at = -1;
        for (var i = sources.Count - 1; i >= 0; i--)
        {
            if (sources[i] is JsonConfigurationSource { Path: { } path } && path.StartsWith("appsettings", StringComparison.Ordinal))
            {
                sources.RemoveAt(i);
                at = i;
            }
        }

        if (at < 0)
        {
            at = sources.Count;
        }

        sources.Insert(at, new JsonConfigurationSource { Path = ConfigName + ".json", Optional = false, ReloadOnChange = false });
        sources.Insert(at + 1, new JsonConfigurationSource { Path = $"{ConfigName}.{environment.EnvironmentName}.json", Optional = true, ReloadOnChange = false });
    }
}
