namespace LoanServicing.LoanApplication.Port.Out;

/// <summary>
/// Stores the first response of a POST under its idempotency key (ADR-0015). In memory in P4, a table in P5 (idempotency_keys).
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Returns the response stored under <paramref name="key"/>, or runs <paramref name="action"/> and stores its
    /// result. Atomic per key: concurrent calls with one key run <paramref name="action"/> once. If
    /// <paramref name="action"/> throws, nothing is stored and the exception propagates.
    /// </summary>
    StoredResponse ComputeIfAbsent(string key, Func<StoredResponse> action);

    /// <summary>What is replayed: the SHA-256 of the request (hex), the HTTP status, an optional Location and the body.</summary>
    sealed record StoredResponse(string RequestHash, int Status, string? Location, string Body);
}
