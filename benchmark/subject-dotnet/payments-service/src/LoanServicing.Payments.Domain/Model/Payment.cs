namespace LoanServicing.Payments.Domain.Model;

/// <summary>Money received for a loan. The idempotency key and request hash make a retried POST return the same payment.</summary>
public sealed record Payment(
    PaymentId Id,
    LoanId LoanId,
    Money Amount,
    DateOnly ReceivedOn,
    string IdempotencyKey,
    string RequestHash,
    DateTimeOffset CreatedAt);
