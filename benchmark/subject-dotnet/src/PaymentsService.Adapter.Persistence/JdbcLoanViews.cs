using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary><c>loan_view</c> table (ADR-0022): the loan facts payments-service learned from <c>loan.events.v1</c>.</summary>
public sealed class JdbcLoanViews(PaymentsDatabase db, TimeProvider clock) : ILoanViews
{
    public void Upsert(Guid loanId, string state, Currency? currency)
    {
        db.RequireActive("Updating the loan view");
        db.Update(
            """
            INSERT INTO loan_view (loan_id, currency, state, updated_at)
            VALUES (@loanId, @currency, @state, @now)
            ON CONFLICT (loan_id) DO UPDATE
               SET state = EXCLUDED.state,
                   currency = COALESCE(EXCLUDED.currency, loan_view.currency),
                   updated_at = EXCLUDED.updated_at
            """,
            ("loanId", loanId),
            ("currency", currency?.Code),
            ("state", state),
            ("now", clock.GetUtcNow()));
    }

    public ILoanViews.LoanView? Find(Guid loanId) =>
        db.Query(
            "SELECT loan_id, currency, state FROM loan_view WHERE loan_id = @id",
            rs => new ILoanViews.LoanView(
                rs.GetGuid(0), rs.IsDBNull(1) ? null : Currency.Of(rs.GetString(1).Trim()), rs.GetString(2)),
            ("id", loanId)).SingleOrDefault();
}
