using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary><c>loan_view</c>: what payments-service learned about loans from loan.events.v1 (ADR-0022).</summary>
public sealed class PostgresLoanViewRepository(PgClient db) : ILoanViewRepository
{
    public void Upsert(LoanId loanId, string? currency, string state, DateTimeOffset at) => db.Execute("""
        INSERT INTO loan_view (loan_id, currency, state, updated_at)
        VALUES (@loan, @currency, @state, @at)
        ON CONFLICT (loan_id) DO UPDATE
           SET currency = COALESCE(EXCLUDED.currency, loan_view.currency),
               state = EXCLUDED.state, updated_at = EXCLUDED.updated_at
         WHERE loan_view.updated_at <= EXCLUDED.updated_at
        """,
        ("loan", loanId.Value), ("currency", currency), ("state", state), ("at", at));

    public LoanView? Find(LoanId loanId) => db.QuerySingleOrDefault(
        "SELECT loan_id, currency, state, updated_at FROM loan_view WHERE loan_id = @loan",
        reader => new LoanView(new LoanId(reader.GetGuid(0)), reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3)),
        ("loan", loanId.Value));
}
