using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>infra/CONTRACT.md: <c>GET /health/live</c> and <c>GET /health/ready</c> answer 200 with <c>{"status":"UP"}</c>.</summary>
public static class HealthEndpoints
{
    private const string Live = "live";
    private const string Ready = "ready";

    public static IServiceCollection AddPaymentsHealthChecks(this IServiceCollection services)
    {
        services.AddSingleton<ReadinessCheck>();
        services.AddHealthChecks()
            .AddCheck<LivenessCheck>("liveness", tags: [Live])
            .AddCheck<ReadinessCheck>("readiness", tags: [Ready]);
        return services;
    }

    public static IEndpointRouteBuilder MapPaymentsHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health", Options(_ => true));
        endpoints.MapHealthChecks("/health/live", Options(r => r.Tags.Contains(Live)));
        endpoints.MapHealthChecks("/health/ready", Options(r => r.Tags.Contains(Ready)));
        return endpoints;
    }

    private static HealthCheckOptions Options(Func<HealthCheckRegistration, bool> predicate) => new()
    {
        Predicate = predicate,
        ResponseWriter = WriteStatus,
    };

    private static Task WriteStatus(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var status = report.Status == HealthStatus.Unhealthy ? "DOWN" : "UP";
        return context.Response.WriteAsync(JsonSerializer.Serialize(new { status }));
    }

    private sealed class LivenessCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(HealthCheckResult.Healthy());
    }

    /// <summary>Healthy once the application has started, like Spring's readiness state.</summary>
    internal sealed class ReadinessCheck : IHealthCheck
    {
        private volatile bool _started;

        public ReadinessCheck(IHostApplicationLifetime lifetime) => lifetime.ApplicationStarted.Register(() => _started = true);

        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(_started ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Starting"));
    }
}
