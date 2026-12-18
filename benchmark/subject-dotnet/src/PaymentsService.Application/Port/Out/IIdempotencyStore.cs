namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>Remembers the response of the first request made with an idempotency key (ADR-0015). Kept for 24 hours.</summary>
public interface IIdempotencyStore
{
    /// <summary>How long a stored response is kept.</summary>
    static TimeSpan Retention => TimeSpan.FromHours(24);

    /// <summary>
    /// Atomic per key. If a live entry exists it is returned and <paramref name="firstRequest"/> is not run.
    /// Otherwise <paramref name="firstRequest"/> runs and its response is stored with <paramref name="requestHash"/>.
    /// If it throws, nothing is stored.
    /// </summary>
    Entry GetOrStore(string key, string requestHash, Func<Response> firstRequest);

    /// <summary>A response to replay: status plus serialized body (<c>null</c> when there is none).</summary>
    sealed record Response(int Status, string? Body);

    /// <summary>What is stored for a key.</summary>
    sealed record Entry(string RequestHash, Response Response);
}
