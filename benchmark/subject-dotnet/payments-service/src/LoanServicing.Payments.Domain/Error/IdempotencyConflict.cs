namespace LoanServicing.Payments.Domain.Error;

/// <summary>An Idempotency-Key was reused with a different request.</summary>
public sealed class IdempotencyConflict(string key)
    : DomainException("idempotency-conflict", $"Idempotency key {key} was already used with a different request");
