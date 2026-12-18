using System.Text.Json;
using LoanServicing.Loans.Adapter.Web;
using LoanServicing.Loans.Host;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

var port = int.TryParse(builder.Configuration["PORT"], out var configuredPort) ? configuredPort : 8080;
builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(port));

builder.Services.AddLoanUseCases();
builder.Services.AddLoanWebAdapter();

// Liveness is "the process runs"; readiness mirrors Spring's readinessState: up between start and shutdown.
builder.Services.AddSingleton<ReadinessState>();
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"])
    .AddCheck<ReadinessHealthCheck>("ready", tags: ["ready"]);

var app = builder.Build();

var readiness = app.Services.GetRequiredService<ReadinessState>();
app.Lifetime.ApplicationStarted.Register(() => readiness.Accepting = true);
app.Lifetime.ApplicationStopping.Register(() => readiness.Accepting = false);

app.UseExceptionHandler();
app.MapControllers();
app.MapHealthChecks("/health", HealthOptions(_ => true));
app.MapHealthChecks("/health/live", HealthOptions(check => check.Tags.Contains("live")));
app.MapHealthChecks("/health/ready", HealthOptions(check => check.Tags.Contains("ready")));

app.Run();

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
