namespace LoanServicing.Loans.Adapter.Web.Idempotency;

/// <summary>The Idempotency-Key was already used with a different request.</summary>
public sealed class IdempotencyConflict(string key)
    : Exception($"Idempotency-Key '{key}' was already used with a different request");
