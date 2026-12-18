using System.Diagnostics;
using LoanServicing.Loans.Domain.Model;
using Npgsql;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>Hand-written mapping between <c>loans</c>/<c>installments</c> rows and the aggregate (ADR-0017).</summary>
internal static class LoanRowMapper
{
    internal const string LoanColumns = "id, borrower_id, principal_amount, currency, annual_rate, term_months, "
        + "state, state_since, days_past_due, version";

    internal const string InstallmentColumns = "number, due_date, principal_due, interest_due, principal_paid, "
        + "interest_paid";

    /// <summary>The <c>loans</c> columns; the installments come from a second query.</summary>
    internal sealed record LoanRow(LoanId Id, BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term,
        LoanState State, long Version)
    {
        internal Loan ToLoan(IReadOnlyList<Installment> installments) =>
            Loan.Rehydrate(Id, Borrower, Principal, Rate, Term, new RepaymentSchedule(installments), State, Version);
    }

    internal static LoanRow ReadLoan(NpgsqlDataReader reader)
    {
        var currency = Currency.GetInstance(reader.GetString(3).Trim());
        var stateSince = reader.IsDBNull(7) ? (DateOnly?)null : reader.GetFieldValue<DateOnly>(7);
        return new LoanRow(
            new LoanId(reader.GetGuid(0)),
            new BorrowerId(reader.GetGuid(1)),
            new Money(reader.GetDecimal(2), currency),
            new InterestRate(Strip(reader.GetDecimal(4))),
            new Term(reader.GetInt32(5)),
            ToState(reader.GetString(6), stateSince, reader.GetInt32(8)),
            reader.GetInt64(9));
    }

    internal static Installment ReadInstallment(NpgsqlDataReader reader, Currency currency) => new(
        reader.GetInt32(0),
        reader.GetFieldValue<DateOnly>(1),
        new Money(reader.GetDecimal(2), currency),
        new Money(reader.GetDecimal(3), currency),
        new Money(reader.GetDecimal(4), currency),
        new Money(reader.GetDecimal(5), currency));

    internal static string StateName(LoanState state) => state switch
    {
        LoanState.Draft => "DRAFT",
        LoanState.Active => "ACTIVE",
        LoanState.Delinquent => "DELINQUENT",
        LoanState.PaidInFull => "PAID_IN_FULL",
        LoanState.Closed => "CLOSED",
        _ => throw new UnreachableException(),
    };

    internal static DateOnly? StateSince(LoanState state) => state switch
    {
        LoanState.Draft => null,
        LoanState.Active a => a.Since,
        LoanState.Delinquent d => d.Since,
        LoanState.PaidInFull p => p.On,
        LoanState.Closed c => c.On,
        _ => throw new UnreachableException(),
    };

    internal static int DaysPastDue(LoanState state) => state is LoanState.Delinquent d ? d.DaysPastDue : 0;

    private static LoanState ToState(string name, DateOnly? since, int daysPastDue) => name switch
    {
        "DRAFT" => new LoanState.Draft(),
        "ACTIVE" => new LoanState.Active(Required(since, name)),
        "DELINQUENT" => new LoanState.Delinquent(Required(since, name), daysPastDue),
        "PAID_IN_FULL" => new LoanState.PaidInFull(Required(since, name)),
        "CLOSED" => new LoanState.Closed(Required(since, name)),
        _ => throw new InvalidOperationException("Unknown loan state in database: " + name),
    };

    private static DateOnly Required(DateOnly? since, string state) =>
        since ?? throw new InvalidOperationException("Loan state " + state + " has no state_since in database");

    // numeric(7,4) comes back as 6.5000; strip the trailing zeros like Money does.
    private static decimal Strip(decimal value) => value == 0m ? 0m : value / 1.0000000000000000000000000000m;
}
