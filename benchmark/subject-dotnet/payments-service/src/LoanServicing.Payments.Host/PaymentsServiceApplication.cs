using System.Text.Json;
using System.Xml;
using LoanServicing.Payments.Adapter.Persistence;
using LoanServicing.Payments.Adapter.Web;
using LoanServicing.Payments.Domain.Saga;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;

namespace LoanServicing.Payments.Host;

/// <summary>
/// The payments-service entry point. It is a class with an explicit <c>Main</c> (loan-service has the global
/// <c>Program</c>), so both hosts can live in one test process and each is a <c>WebApplicationFactory</c> entry point.
/// Configuration comes from <c>payments.json</c> (Spring's <c>spring.config.name=payments</c>), then the usual sources.
/// </summary>
public sealed class PaymentsServiceApplication
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // payments.json is the lowest source, so environment variables, arguments and test UseSetting values win.
        builder.Configuration.Sources.Insert(0, new JsonConfigurationSource
        {
            Path = "payments.json",
            Optional = false,
            FileProvider = new PhysicalFileProvider(AppContext.BaseDirectory),
        });

        // DATABASE_URL (the runtime contract) wins over payments.json when it is set.
        DatabaseUrl.Apply(builder.Configuration, builder.Configuration["DATABASE_URL"]);

        var port = int.TryParse(builder.Configuration["PORT"], out var configuredPort) ? configuredPort : 8080;
        builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(port));

        var connectionString = PaymentsConnectionString(builder.Configuration);
        var schema = builder.Configuration["Payments:Database:Schema"] ?? "payments";
        var kafkaBootstrapServers = builder.Configuration["KAFKA_BOOTSTRAP_SERVERS"] ?? "localhost:9092";

        builder.Services.AddPaymentsUseCases(connectionString, kafkaBootstrapServers, SagaPolicyOf(builder.Configuration));
        builder.Services.AddPaymentsWebAdapter();
        if (builder.Configuration.GetValue("Payments:Jobs:Enabled", true))
        {
            builder.Services.AddHostedService<JobsScheduler>();
        }

        if (builder.Configuration.GetValue("Payments:Consumer:Enabled", true))
        {
            builder.Services.AddHostedService<PaymentsConsumers>();
        }

        // Liveness is "the process runs"; readiness mirrors Spring's readinessState: up between start and shutdown.
        builder.Services.AddSingleton<ReadinessState>();
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"])
            .AddCheck<ReadinessHealthCheck>("ready", tags: ["ready"]);

        var app = builder.Build();

        // Local runs and tests apply the shared migrations at start-up; deployed environments run them as a job (ADR-0018).
        if (app.Configuration.GetValue("Payments:Migrations:Enabled", true))
        {
            DatabaseMigrator.Migrate(connectionString,
                app.Configuration["Payments:Migrations:Location"] ?? "infra/docker/db/migrations/payments", schema);
        }

        var readiness = app.Services.GetRequiredService<ReadinessState>();
        app.Lifetime.ApplicationStarted.Register(() => readiness.Accepting = true);
        app.Lifetime.ApplicationStopping.Register(() => readiness.Accepting = false);

        app.UseExceptionHandler();
        app.MapControllers();
        app.MapHealthChecks("/health", HealthOptions(_ => true));
        app.MapHealthChecks("/health/live", HealthOptions(check => check.Tags.Contains("live")));
        app.MapHealthChecks("/health/ready", HealthOptions(check => check.Tags.Contains("ready")));

        app.Run();
    }

    /// <summary>Reads <c>Payments:Saga:Timeout</c> (TimeSpan or ISO 8601 such as <c>PT5M</c>) and <c>MaxResends</c>.</summary>
    internal static SagaPolicy SagaPolicyOf(IConfiguration configuration)
    {
        var timeout = ParseTimeout(configuration["Payments:Saga:Timeout"] ?? "PT5M");
        return new SagaPolicy(timeout, configuration.GetValue("Payments:Saga:MaxResends", 3));
    }

    internal static TimeSpan ParseTimeout(string text) =>
        text.StartsWith('P') || text.StartsWith("-P", StringComparison.Ordinal)
            ? XmlConvert.ToTimeSpan(text)
            : TimeSpan.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    // The payments tables live in their own schema, loan-service has its own (ADR-0022): Hikari's schema in Java.
    private static string PaymentsConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("Payments")
            ?? throw new InvalidOperationException("ConnectionStrings:Payments is not configured");
        var schema = configuration["Payments:Database:Schema"] ?? "payments";
        return DatabaseMigrator.WithSearchPath(configured, schema);
    }

    private static HealthCheckOptions HealthOptions(Func<HealthCheckRegistration, bool> predicate) => new()
    {
        Predicate = predicate,
        ResultStatusCodes =
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
        },
        ResponseWriter = (context, report) =>
        {
            context.Response.ContentType = "application/json";
            var status = report.Status == HealthStatus.Unhealthy ? "DOWN" : "UP";
            return context.Response.WriteAsync(JsonSerializer.Serialize(new { status }));
        },
    };
}
