using LoanServicing.LoanApplication.Error;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanAdapterPersistence;

/// <summary>
/// Stores the aggregate with explicit SQL (ADR-0017). <c>Save</c> must run inside a transaction: the version-checked
/// update (ADR-0019) locks the loan row, and the installment rewrite and the outbox insert share its fate.
/// </summary>
public sealed class JdbcLoanRepository : ILoanRepository
{
    private readonly JdbcClient _jdbc;

    public JdbcLoanRepository(JdbcClient jdbc)
    {
        _jdbc = jdbc;
    }

    public Loan? FindById(LoanId id)
    {
        // The header is read to its end before the installments: a connection runs one reader at a time.
        List<LoanRowMapper.Header> headers = _jdbc.Query("SELECT * FROM loans WHERE id = @id", p => p.Set("id", id.Value), LoanRowMapper.ToHeader);
        if (headers.Count == 0)
        {
            return null;
        }

        LoanRowMapper.Header header = headers[0];
        Currency currency = header.Principal.Currency;
        List<Installment> installments = _jdbc.Query(
            "SELECT * FROM installments WHERE loan_id = @id ORDER BY number",
            p => p.Set("id", id.Value),
            rs => LoanRowMapper.ToInstallment(rs, currency));
        return LoanRowMapper.ToLoan(header, installments);
    }

    public void Save(Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);
        if (loan.StoredVersion < 0)
        {
            Insert(loan);
        }
        else
        {
            Update(loan);
        }

        WriteInstallments(loan);
    }

    private void Insert(Loan loan) =>
        _jdbc.Update(
            """
            INSERT INTO loans (id, borrower_id, principal_amount, currency, annual_rate, term_months,
                               state, state_since, days_past_due, version, created_at, updated_at)
            VALUES (@id, @borrower, @principal, @currency, @rate, @term, @state, @since, @days, 0, now(), now())
            """,
            p => p.Set("id", loan.Id.Value)
                .Set("borrower", loan.Borrower.Value)
                .Set("principal", loan.Principal.Amount)
                .Set("currency", loan.Principal.Currency.CurrencyCode)
                .Set("rate", loan.Rate.AnnualPercent)
                .Set("term", loan.Term.Months)
                .Set("state", LoanRowMapper.StateName(loan.State))
                .Set("since", LoanRowMapper.StateSince(loan.State))
                .Set("days", LoanRowMapper.DaysPastDue(loan.State)));

    private void Update(Loan loan)
    {
        int updated = _jdbc.Update(
            """
            UPDATE loans SET state = @state, state_since = @since, days_past_due = @days,
                             version = version + 1, updated_at = now()
            WHERE id = @id AND version = @version
            """,
            p => p.Set("id", loan.Id.Value)
                .Set("state", LoanRowMapper.StateName(loan.State))
                .Set("since", LoanRowMapper.StateSince(loan.State))
                .Set("days", LoanRowMapper.DaysPastDue(loan.State))
                .Set("version", loan.StoredVersion));
        if (updated == 0)
        {
            throw new ConcurrentModification(loan.Id);
        }
    }

    /// <summary>Inserts what is new and delete-and-inserts what was paid since; untouched installments are not written.</summary>
    private void WriteInstallments(Loan loan)
    {
        Dictionary<int, (decimal Principal, decimal Interest)> stored = _jdbc
            .Query(
                "SELECT number, principal_paid, interest_paid FROM installments WHERE loan_id = @id",
                p => p.Set("id", loan.Id.Value),
                rs => (Number: LoanRowMapper.Get<int>(rs, "number"), Principal: LoanRowMapper.Get<decimal>(rs, "principal_paid"), Interest: LoanRowMapper.Get<decimal>(rs, "interest_paid")))
            .ToDictionary(r => r.Number, r => (r.Principal, r.Interest));
        foreach (Installment installment in loan.Schedule.Installments)
        {
            bool exists = stored.TryGetValue(installment.Number, out var existing);
            if (exists && existing.Principal == installment.PrincipalPaid.Amount && existing.Interest == installment.InterestPaid.Amount)
            {
                continue;
            }

            if (exists)
            {
                _jdbc.Update(
                    "DELETE FROM installments WHERE loan_id = @id AND number = @number",
                    p => p.Set("id", loan.Id.Value).Set("number", installment.Number));
            }

            _jdbc.Update(
                """
                INSERT INTO installments (loan_id, number, due_date, principal_due, interest_due,
                                          principal_paid, interest_paid)
                VALUES (@id, @number, @due, @principalDue, @interestDue, @principalPaid, @interestPaid)
                """,
                p => p.Set("id", loan.Id.Value)
                    .Set("number", installment.Number)
                    .Set("due", installment.DueDate)
                    .Set("principalDue", installment.PrincipalDue.Amount)
                    .Set("interestDue", installment.InterestDue.Amount)
                    .Set("principalPaid", installment.PrincipalPaid.Amount)
                    .Set("interestPaid", installment.InterestPaid.Amount));
        }
    }
}
