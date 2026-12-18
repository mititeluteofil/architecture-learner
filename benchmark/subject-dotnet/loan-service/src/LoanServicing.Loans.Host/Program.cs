using System.Text.Json;
using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Adapter.Web;
using LoanServicing.Loans.Host;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// DATABASE_URL (the runtime contract) wins over appsettings when it is set.
DatabaseUrl.Apply(builder.Configuration, builder.Configuration["DATABASE_URL"]);

var port = int.TryParse(builder.Configuration["PORT"], out var configuredPort) ? configuredPort : 8080;
builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(port));

var connectionString = LoanConnectionString(builder.Configuration);
var schema = builder.Configuration["Loan:Database:Schema"] ?? "loan";
var kafkaBootstrapServers = builder.Configuration["KAFKA_BOOTSTRAP_SERVERS"] ?? "localhost:9092";

builder.Services.AddLoanUseCases(connectionString, kafkaBootstrapServers);
builder.Services.AddLoanWebAdapter();
if (builder.Configuration.GetValue("Loan:Outbox:Relay:Enabled", true))
{
    builder.Services.AddHostedService<OutboxScheduler>();
}

if (builder.Configuration.GetValue("Loan:Consumer:Enabled", true))
{
    builder.Services.AddHostedService<LoanCommandConsumer>();
}

// Liveness is "the process runs"; readiness mirrors Spring's readinessState: up between start and shutdown.
builder.Services.AddSingleton<ReadinessState>();
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"])
    .AddCheck<ReadinessHealthCheck>("ready", tags: ["ready"]);

var app = builder.Build();

// Local runs and tests apply the shared migrations at start-up; deployed environments run them as a job (ADR-0018).
if (app.Configuration.GetValue("Loan:Migrations:Enabled", true))
{
    DatabaseMigrator.Migrate(connectionString,
        app.Configuration["Loan:Migrations:Location"] ?? "infra/docker/db/migrations/loan", schema);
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

// The loan tables live in their own schema, payments-service has its own (ADR-0022): Hikari's schema in Java.
static string LoanConnectionString(IConfiguration configuration)
{
    var configured = configuration.GetConnectionString("Loan")
        ?? throw new InvalidOperationException("ConnectionStrings:Loan is not configured");
    var schema = configuration["Loan:Database:Schema"] ?? "loan";
    return DatabaseMigrator.WithSearchPath(configured, schema);
}

static HealthCheckOptions HealthOptions(Func<HealthCheckRegistration, bool> predicate) => new()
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

public partial class Program;
