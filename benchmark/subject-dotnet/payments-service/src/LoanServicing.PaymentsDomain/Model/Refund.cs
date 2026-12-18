namespace LoanServicing.PaymentsDomain.Model;

/// <summary>A refund is its own step, so it can fail and be retried (ADR-0023).</summary>
public sealed record Refund
{
    public Refund(RefundId id, PaymentId paymentId, Money amount, RefundReason reason, RefundStatus status, int attempts)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(amount);
        Id = id;
        PaymentId = paymentId;
        Amount = amount;
        Reason = reason;
        Status = status;
        Attempts = attempts;
    }

    public RefundId Id { get; }

    public PaymentId PaymentId { get; }

    public Money Amount { get; }

    public RefundReason Reason { get; }

    public RefundStatus Status { get; }

    public int Attempts { get; }

    public static Refund Request(PaymentId paymentId, Money amount, RefundReason reason) =>
        new(RefundId.NewId(), paymentId, amount, reason, RefundStatus.PENDING, 0);

    public Refund Succeeded() => new(Id, PaymentId, Amount, Reason, RefundStatus.SUCCEEDED, Attempts + 1);

    /// <summary>One more failed attempt; stays pending while the saga still retries, <paramref name="finalAttempt"/> ends it.</summary>
    public Refund Failed(bool finalAttempt) =>
        new(Id, PaymentId, Amount, Reason, finalAttempt ? RefundStatus.FAILED : RefundStatus.PENDING, Attempts + 1);
}

/// <summary>Where a refund stands. Names are the stored values.</summary>
public enum RefundStatus
{
    PENDING,
    SUCCEEDED,
    FAILED,
}
