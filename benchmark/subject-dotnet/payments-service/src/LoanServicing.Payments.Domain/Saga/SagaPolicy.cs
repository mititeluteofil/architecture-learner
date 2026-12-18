namespace LoanServicing.Payments.Domain.Saga;

/// <summary>How long to wait for loan-service and how often to ask again (ADR-0023: 5 minutes, at most 3 resends).</summary>
public sealed record SagaPolicy
{
    public static readonly SagaPolicy Default = new(TimeSpan.FromMinutes(5), 3);

    public SagaPolicy(TimeSpan timeout, int maxResends)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentException("timeout must be positive", nameof(timeout));
        }

        if (maxResends < 0)
        {
            throw new ArgumentException("maxResends must not be negative", nameof(maxResends));
        }

        Timeout = timeout;
        MaxResends = maxResends;
    }

    public TimeSpan Timeout { get; }

    public int MaxResends { get; }
}
