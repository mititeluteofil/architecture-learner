namespace LoanServicing.PaymentsService.Domain.Saga;

/// <summary>ADR-0023: wait <c>Timeout</c> for a reply, resend at most <c>MaxResends</c> times, then fail.</summary>
public sealed record SagaPolicy
{
    public TimeSpan Timeout { get; }

    public int MaxResends { get; }

    public SagaPolicy(TimeSpan timeout, int maxResends)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentException($"timeout must be positive but was {timeout}", nameof(timeout));
        }

        if (maxResends < 0)
        {
            throw new ArgumentException($"maxResends must not be negative but was {maxResends}", nameof(maxResends));
        }

        Timeout = timeout;
        MaxResends = maxResends;
    }

    public static SagaPolicy Standard() => new(TimeSpan.FromMinutes(5), 3);
}
