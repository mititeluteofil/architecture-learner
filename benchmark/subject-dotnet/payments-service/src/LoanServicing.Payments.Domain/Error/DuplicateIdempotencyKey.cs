namespace LoanServicing.Payments.Domain.Error;

/// <summary>Two requests with the same key raced; the loser can simply retry.</summary>
public sealed class DuplicateIdempotencyKey(string key)
    : DomainException("duplicate-idempotency-key", $"Idempotency key {key} is being processed by another request");
