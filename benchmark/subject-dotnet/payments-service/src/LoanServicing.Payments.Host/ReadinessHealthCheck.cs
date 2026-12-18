using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LoanServicing.Payments.Host;

/// <summary>Whether the application accepts traffic: set after start-up, cleared when shutdown begins.</summary>
public sealed class ReadinessState
{
    private volatile bool _accepting;

    public bool Accepting
    {
        get => _accepting;
        set => _accepting = value;
    }
}

public sealed class ReadinessHealthCheck(ReadinessState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(state.Accepting ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
}
