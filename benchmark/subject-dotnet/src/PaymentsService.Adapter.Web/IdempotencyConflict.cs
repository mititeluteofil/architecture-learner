namespace LoanServicing.PaymentsService.Adapter.Web;

/// <summary>An Idempotency-Key was reused for a different request (ADR-0015); answered with 422.</summary>
public sealed class IdempotencyConflict(string key)
    : Exception($"Idempotency-Key '{key}' was already used for a different request")
{
    public const string ErrorCode = "idempotency-conflict";

    public string Code => ErrorCode;
}
