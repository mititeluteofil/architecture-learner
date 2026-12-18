using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// Explicit SQL over <see cref="PgClient"/> (ADR-0017). Saving upserts <c>loans</c> with a version check (ADR-0019),
/// then deletes and re-inserts the installments that changed. It must run inside the caller's transaction.
/// Stored versions start at 1; a freshly originated loan still carries version 0.
/// </summary>
public sealed class PostgresLoanRepository(PgClient db, TimeProvider clock) : ILoanRepository
{
    private const string Upsert = """
        INSERT INTO loans (id, borrower_id, principal_amount, currency, annual_rate, term_months, state,
                           state_since, days_past_due, version, created_at, updated_at)
        VALUES (@id, @borrower, @principal, @currency, @rate, @term, @state, @since, @days, 1, @now, @now)
        ON CONFLICT (id) DO UPDATE
           SET state = EXCLUDED.state, state_since = EXCLUDED.state_since,
               days_past_due = EXCLUDED.days_past_due, version = loans.version + 1,
               updated_at = EXCLUDED.updated_at
         WHERE loans.version = @expected
        """;

    private const string InsertInstallment = """
        INSERT INTO installments (loan_id, number, due_date, principal_due, interest_due, principal_paid,
                                  interest_paid)
        VALUES (@loan, @number, @due, @principalDue, @interestDue, @principalPaid, @interestPaid)
        """;

    public Loan? FindById(LoanId id)
    {
        var row = db.QuerySingleOrDefault(
            "SELECT " + LoanRowMapper.LoanColumns + " FROM loans WHERE id = @id",
            LoanRowMapper.ReadLoan, ("id", id.Value));
        return row?.ToLoan(Installments(id, row.Principal.Currency));
    }

    public void Save(Loan loan)
    {
        var state = loan.State;
        var updated = db.Execute(Upsert,
            ("id", loan.Id.Value),
            ("borrower", loan.Borrower.Value),
            ("principal", loan.Principal.Amount),
            ("currency", loan.Principal.Currency.Code),
            ("rate", loan.Rate.AnnualPercent),
            ("term", loan.Term.Months),
            ("state", LoanRowMapper.StateName(state)),
            ("since", LoanRowMapper.StateSince(state)),
            ("days", LoanRowMapper.DaysPastDue(state)),
            ("now", clock.GetUtcNow()),
            ("expected", loan.Version));
        if (updated == 0)
        {
            throw new ConcurrentModification(loan.Id.ToString(), loan.Version);
        }

        SaveInstallments(loan);
        loan.MarkPersisted(loan.Version + 1);
    }

    private List<Installment> Installments(LoanId id, Currency currency) =>
        db.Query("SELECT " + LoanRowMapper.InstallmentColumns + " FROM installments WHERE loan_id = @id ORDER BY number",
            reader => LoanRowMapper.ReadInstallment(reader, currency), ("id", id.Value));

    private void SaveInstallments(Loan loan)
    {
        var stored = Installments(loan.Id, loan.Principal.Currency).ToDictionary(i => i.Number);
        foreach (var installment in loan.Schedule.Installments)
        {
            var found = stored.Remove(installment.Number, out var existing);
            if (found && installment.Equals(existing))
            {
                continue;
            }

            if (found)
            {
                DeleteInstallment(loan.Id, installment.Number);
            }

            Insert(loan.Id, installment);
        }

        foreach (var number in stored.Keys)
        {
            DeleteInstallment(loan.Id, number);
        }
    }

    private void DeleteInstallment(LoanId id, int number) =>
        db.Execute("DELETE FROM installments WHERE loan_id = @loan AND number = @number",
            ("loan", id.Value), ("number", number));

    private void Insert(LoanId id, Installment installment) =>
        db.Execute(InsertInstallment,
            ("loan", id.Value),
            ("number", installment.Number),
            ("due", installment.DueDate),
            ("principalDue", installment.PrincipalDue.Amount),
            ("interestDue", installment.InterestDue.Amount),
            ("principalPaid", installment.PrincipalPaid.Amount),
            ("interestPaid", installment.InterestPaid.Amount));
}
