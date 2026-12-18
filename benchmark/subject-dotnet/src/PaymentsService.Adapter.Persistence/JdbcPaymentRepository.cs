using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary><c>payments</c> table. Payments are immutable once received, so there is only an insert.</summary>
public sealed class JdbcPaymentRepository(PaymentsDatabase db, TimeProvider clock) : IPaymentRepository
{
    public void Save(Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        db.RequireActive("Saving a payment");
        db.Update(
            """
            INSERT INTO payments (id, loan_id, amount, currency, received_on, created_at)
            VALUES (@id, @loanId, @amount, @currency, @receivedOn, @createdAt)
            """,
            ("id", payment.Id.Value),
            ("loanId", payment.LoanId),
            ("amount", payment.Amount.Amount),
            ("currency", payment.Amount.Currency.Code),
            ("receivedOn", payment.ReceivedOn),
            ("createdAt", clock.GetUtcNow()));
    }

    public Payment? FindById(Guid id) =>
        db.Query(
            "SELECT id, loan_id, amount, currency, received_on FROM payments WHERE id = @id",
            rs => new Payment(
                new PaymentId(rs.GetGuid(0)),
                rs.GetGuid(1),
                new Money(rs.GetDecimal(2), Currency.Of(rs.GetString(3).Trim())),
                rs.GetFieldValue<DateOnly>(4)),
            ("id", id)).SingleOrDefault();
}
