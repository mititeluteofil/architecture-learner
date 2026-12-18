using System.Security.Cryptography;
using System.Text;

namespace LoanServicing.Payments.Domain.Model;

/// <summary>Money going back to the payer. A separate step with its own attempts, so it can fail and be retried.</summary>
public sealed record Refund(
    RefundId Id,
    PaymentId PaymentId,
    SagaId SagaId,
    Money Amount,
    RefundCause Cause,
    RefundStatus Status,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? IssuedAt)
{
    /// <summary>A saga has at most one refund, so its id is derived from the saga id: asking twice yields the same refund.</summary>
    public static RefundId IdFor(SagaId sagaId)
    {
        // Same as java.util.UUID.nameUUIDFromBytes: MD5, then version 3 and the IETF variant, big-endian.
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"refund:{sagaId}"));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new RefundId(new Guid(hash, bigEndian: true));
    }

    public static Refund Pending(PaymentId paymentId, SagaId sagaId, Money amount, RefundCause cause, DateTimeOffset now) =>
        new(IdFor(sagaId), paymentId, sagaId, amount, cause, RefundStatus.PENDING, 0, null, now, null);
}
