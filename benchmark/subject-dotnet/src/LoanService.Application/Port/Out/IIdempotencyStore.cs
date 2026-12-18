namespace LoanServicing.LoanService.Application.Port.Out;

/// <summary>
/// Remembers the response of the first request made with an idempotency key (ADR-0015).
/// Entries are kept for 24 hours.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>How long a stored response is kept.</summary>
    static TimeSpan Retention => TimeSpan.FromHours(24);

    /// <summary>
    /// Atomic per key. If a live entry exists for <paramref name="key"/> it is returned and
    /// <paramref name="firstRequest"/> is not run. Otherwise <paramref name="firstRequest"/> runs, its response is
    /// stored with <paramref name="requestHash"/> and returned. Concurrent calls with the same key wait for the
    /// first one. If <paramref name="firstRequest"/> throws, nothing is stored and the exception propagates, so the
    /// client may retry with the same key.
    /// <para>The caller compares <see cref="Entry.RequestHash"/> with its own hash to detect a key reused for another request.</para>
    /// </summary>
    Entry GetOrStore(string key, string requestHash, Func<Response> firstRequest);

    /// <summary>A response to replay: status plus serialized body (<c>null</c> when there is none).</summary>
    sealed record Response(int Status, string? Body);

    /// <summary>What is stored for a key.</summary>
    sealed record Entry(string RequestHash, Response Response);
}
