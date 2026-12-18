namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>Retries with exponential backoff (1 s up to 30 s, 5 retries), then publishes to <c>&lt;topic&gt;.dlt</c> (ADR-0024).</summary>
public static class KafkaErrorHandling
{
    public const int MaxRetries = 5;
    public const long InitialIntervalMs = 1_000;
    public const long MaxIntervalMs = 30_000;
    public const double Multiplier = 2.0;

    /// <summary>The waits before each retry: 1, 2, 4, 8, 16 s.</summary>
    public static IReadOnlyList<TimeSpan> BackOffIntervals()
    {
        var intervals = new List<TimeSpan>(MaxRetries);
        double next = InitialIntervalMs;
        for (var i = 0; i < MaxRetries; i++)
        {
            intervals.Add(TimeSpan.FromMilliseconds(Math.Min(next, MaxIntervalMs)));
            next *= Multiplier;
        }

        return intervals;
    }

    /// <summary>A malformed message can never succeed, so it is not retried.</summary>
    public static bool IsRetryable(Exception exception) => exception is not MalformedMessageException;
}
