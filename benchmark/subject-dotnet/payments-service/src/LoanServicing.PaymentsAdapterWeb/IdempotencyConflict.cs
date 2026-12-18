namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>An idempotency key was reused with a different request body (ADR-0015); mapped to 422.</summary>
public sealed class IdempotencyConflict : Exception
{
    public IdempotencyConflict(string key) : base("Idempotency key '" + key + "' was already used with a different request")
    {
    }
}
