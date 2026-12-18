using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsAdapterPersistence;

public sealed class JdbcRefundRepository : IRefundRepository
{
    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public JdbcRefundRepository(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    public Refund? FindByPayment(PaymentId paymentId)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        List<Refund> found = _jdbc.Query(
            "SELECT id, payment_id, amount, currency, reason, status, attempts FROM refunds WHERE payment_id = @payment",
            p => p.Set("payment", paymentId.Value),
            rs => new Refund(
                new RefundId(Rows.Get<Guid>(rs, "id")),
                new PaymentId(Rows.Get<Guid>(rs, "payment_id")),
                Rows.MoneyOf(rs, "amount", Rows.Text(rs, "currency"))!,
                Enum.Parse<RefundReason>(Rows.Text(rs, "reason")),
                Enum.Parse<RefundStatus>(Rows.Text(rs, "status")),
                Rows.Get<int>(rs, "attempts")));
        return found.Count == 0 ? null : found[0];
    }

    public void Save(Refund refund)
    {
        ArgumentNullException.ThrowIfNull(refund);
        _jdbc.Update(
            """
            INSERT INTO refunds (id, payment_id, amount, currency, reason, status, attempts, created_at, updated_at)
            VALUES (@id, @payment, @amount, @currency, @reason, @status, @attempts, @now, @now)
            ON CONFLICT (id) DO UPDATE SET status = EXCLUDED.status, attempts = EXCLUDED.attempts,
                updated_at = EXCLUDED.updated_at
            """,
            p => p.Set("id", refund.Id.Value)
                .Set("payment", refund.PaymentId.Value)
                .Set("amount", refund.Amount.Amount)
                .Set("currency", refund.Amount.Currency.CurrencyCode)
                .Set("reason", refund.Reason.ToString())
                .Set("status", refund.Status.ToString())
                .Set("attempts", refund.Attempts)
                .Set("now", _clock.GetUtcNow().UtcDateTime));
    }
}
