using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsAdapterPersistence;

public sealed class JdbcPaymentRepository : IPaymentRepository
{
    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public JdbcPaymentRepository(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    public Payment? FindById(PaymentId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        List<Payment> found = _jdbc.Query(
            """
            SELECT id, loan_id, amount, currency, received_on, applied_amount, excess_amount, rejection_reason
            FROM payments WHERE id = @id
            """,
            p => p.Set("id", id.Value),
            rs =>
            {
                string currency = Rows.Text(rs, "currency");
                string? rejection = Rows.NullableText(rs, "rejection_reason");
                return new Payment(
                    new PaymentId(Rows.Get<Guid>(rs, "id")),
                    new LoanId(Rows.Get<Guid>(rs, "loan_id")),
                    Rows.MoneyOf(rs, "amount", currency)!,
                    Rows.Get<DateOnly>(rs, "received_on"),
                    Rows.MoneyOf(rs, "applied_amount", currency),
                    Rows.MoneyOf(rs, "excess_amount", currency),
                    rejection is null ? null : Enum.Parse<RejectionReason>(rejection));
            });
        return found.Count == 0 ? null : found[0];
    }

    public void Save(Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        _jdbc.Update(
            """
            INSERT INTO payments (id, loan_id, amount, currency, received_on, applied_amount, excess_amount,
                                  rejection_reason, created_at, updated_at)
            VALUES (@id, @loan, @amount, @currency, @receivedOn, @applied, @excess, @rejection, @now, @now)
            ON CONFLICT (id) DO UPDATE SET applied_amount = EXCLUDED.applied_amount,
                excess_amount = EXCLUDED.excess_amount, rejection_reason = EXCLUDED.rejection_reason,
                updated_at = EXCLUDED.updated_at
            """,
            p => p.Set("id", payment.Id.Value)
                .Set("loan", payment.LoanId.Value)
                .Set("amount", payment.Amount.Amount)
                .Set("currency", payment.Amount.Currency.CurrencyCode)
                .Set("receivedOn", payment.ReceivedOn)
                .Set("applied", payment.Applied?.Amount)
                .Set("excess", payment.Excess?.Amount)
                .Set("rejection", payment.Rejection?.ToString())
                .Set("now", _clock.GetUtcNow().UtcDateTime));
    }
}
