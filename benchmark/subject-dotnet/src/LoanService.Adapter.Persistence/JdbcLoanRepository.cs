using LoanServicing.LoanService.Application.Error;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Persistence;

/// <summary>
/// Explicit SQL over <see cref="LoanDatabase"/> (ADR-0017). Saving is one upsert guarded by the version (ADR-0019), then
/// a delete and insert of the installments that changed. Version 0 means never saved; the first insert stores 1.
/// <see cref="Save"/> must run inside the use case's transaction.
/// </summary>
public sealed class JdbcLoanRepository(LoanDatabase db) : ILoanRepository
{
    private const string Upsert = """
        INSERT INTO loans (id, borrower_id, principal_amount, currency, annual_rate, term_months,
                           state, state_since, days_past_due, version, created_at, updated_at)
        VALUES (@id, @borrowerId, @principal, @currency, @rate, @termMonths,
                @state, @stateSince, @daysPastDue, 1, now(), now())
        ON CONFLICT (id) DO UPDATE
           SET state = EXCLUDED.state,
               state_since = EXCLUDED.state_since,
               days_past_due = EXCLUDED.days_past_due,
               version = loans.version + 1,
               updated_at = EXCLUDED.updated_at
         WHERE loans.version = @version
        """;

    private const string SelectLoan = """
        SELECT id, borrower_id, principal_amount, currency, annual_rate, term_months, state, state_since,
               days_past_due, version
          FROM loans WHERE id = @id
        """;

    private const string SelectInstallments = """
        SELECT number, due_date, principal_due, interest_due, principal_paid, interest_paid
          FROM installments WHERE loan_id = @id ORDER BY number
        """;

    private const string InsertInstallment = """
        INSERT INTO installments (loan_id, number, due_date, principal_due, interest_due,
                                  principal_paid, interest_paid)
        VALUES (@loanId, @number, @dueDate, @principalDue, @interestDue, @principalPaid, @interestPaid)
        """;

    public Loan? FindById(LoanId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var header = db.Query(SelectLoan, LoanRowMapper.ReadHeader, ("id", id.Value)).SingleOrDefault();
        return header is null ? null : LoanRowMapper.ToLoan(header, Installments(id.Value, header.Currency));
    }

    public void Save(Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);
        db.RequireActive("Saving a loan");
        var id = loan.Id.Value;
        var rows = db.Update(
            Upsert,
            ("id", id),
            ("borrowerId", loan.Borrower.Value),
            ("principal", loan.Principal.Amount),
            ("currency", loan.Principal.Currency.Code),
            ("rate", LoanRowMapper.RateForColumn(loan.Rate.AnnualPercent)),
            ("termMonths", loan.Term.Months),
            ("state", LoanRowMapper.StateName(loan.State)),
            ("stateSince", LoanRowMapper.StateSince(loan.State)),
            ("daysPastDue", LoanRowMapper.DaysPastDue(loan.State)),
            ("version", loan.Version));
        if (rows != 1)
        {
            throw new ConcurrentModification(id);
        }

        SaveInstallments(loan);
    }

    private void SaveInstallments(Loan loan)
    {
        var id = loan.Id.Value;
        var stored = loan.Version == 0
            ? new Dictionary<int, Installment>()
            : Installments(id, loan.Principal.Currency).ToDictionary(i => i.Number);
        foreach (var installment in loan.Schedule.Installments)
        {
            stored.TryGetValue(installment.Number, out var existing);
            if (installment.Equals(existing))
            {
                continue;
            }

            if (existing is not null)
            {
                db.Update("DELETE FROM installments WHERE loan_id = @id AND number = @number",
                    ("id", id), ("number", installment.Number));
            }

            db.Update(
                InsertInstallment,
                ("loanId", id),
                ("number", installment.Number),
                ("dueDate", installment.DueDate),
                ("principalDue", installment.PrincipalDue.Amount),
                ("interestDue", installment.InterestDue.Amount),
                ("principalPaid", installment.PrincipalPaid.Amount),
                ("interestPaid", installment.InterestPaid.Amount));
        }
    }

    private List<Installment> Installments(Guid id, Currency currency) =>
        db.Query(SelectInstallments, rs => LoanRowMapper.ReadInstallment(rs, currency), ("id", id));
}
