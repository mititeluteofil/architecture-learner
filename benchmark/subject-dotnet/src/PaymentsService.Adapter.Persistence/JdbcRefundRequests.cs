using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary><c>refunds</c> table: the saga's refund requests, and the queue the refund worker drains.</summary>
public sealed class JdbcRefundRequests(PaymentsDatabase db, TimeProvider clock) : IRefundRequests
{
    public void Request(Guid refundId, Guid paymentId, Guid sagaId, Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        db.RequireActive("Requesting a refund");
        db.Update(
            """
            INSERT INTO refunds (id, payment_id, saga_id, amount, currency, status, attempts, requested_at)
            VALUES (@id, @paymentId, @sagaId, @amount, @currency, 'REQUESTED', 0, @now)
            ON CONFLICT (id) DO NOTHING
            """,
            ("id", refundId),
            ("paymentId", paymentId),
            ("sagaId", sagaId),
            ("amount", amount.Amount),
            ("currency", amount.Currency.Code),
            ("now", clock.GetUtcNow()));
    }

    public IReadOnlyList<IRefundRequests.Refund> LockRequested(int limit)
    {
        db.RequireActive("Locking refunds");
        return db.Query(
            """
            SELECT id, payment_id, saga_id, amount, currency, attempts
              FROM refunds WHERE status = 'REQUESTED'
             ORDER BY requested_at, id
             LIMIT @limit
               FOR UPDATE SKIP LOCKED
            """,
            rs => new IRefundRequests.Refund(
                rs.GetGuid(0), rs.GetGuid(1), rs.GetGuid(2),
                new Money(rs.GetDecimal(3), Currency.Of(rs.GetString(4).Trim())),
                rs.GetInt32(5)),
            ("limit", limit));
    }

    public void MarkIssued(Guid refundId) =>
        db.Update(
            "UPDATE refunds SET status = 'ISSUED', issued_at = @now WHERE id = @id",
            ("id", refundId), ("now", clock.GetUtcNow()));

    public void RecordFailure(Guid refundId) =>
        db.Update("UPDATE refunds SET attempts = attempts + 1 WHERE id = @id", ("id", refundId));
}
