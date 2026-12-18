using LoanServicing.LoanDomain.Model;
using Npgsql;

namespace LoanServicing.LoanAdapterPersistence;

/// <summary>Hand-written mapping between rows and the aggregate (ADR-0017).</summary>
internal static class LoanRowMapper
{
    /// <summary>A loan row without its installments: the reader is closed before the installments are read.</summary>
    internal sealed record Header(LoanId Id, BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, LoanState State, long Version);

    internal static Header ToHeader(NpgsqlDataReader rs)
    {
        Currency currency = Currency.GetInstance(rs.GetString(rs.GetOrdinal("currency")).Trim());
        return new Header(
            new LoanId(Get<Guid>(rs, "id")),
            new BorrowerId(Get<Guid>(rs, "borrower_id")),
            new Money(Get<decimal>(rs, "principal_amount"), currency),
            new InterestRate(Rate(Get<decimal>(rs, "annual_rate"))),
            new Term(Get<int>(rs, "term_months")),
            State(rs.GetString(rs.GetOrdinal("state")), Nullable<DateOnly>(rs, "state_since"), Nullable<int>(rs, "days_past_due")),
            Get<long>(rs, "version"));
    }

    internal static Loan ToLoan(Header h, IReadOnlyList<Installment> installments) =>
        Loan.Restore(h.Id, h.Borrower, h.Principal, h.Rate, h.Term, new RepaymentSchedule(installments), h.State, h.Version);

    internal static Installment ToInstallment(NpgsqlDataReader rs, Currency currency) =>
        new(Get<int>(rs, "number"), Get<DateOnly>(rs, "due_date"),
            new Money(Get<decimal>(rs, "principal_due"), currency),
            new Money(Get<decimal>(rs, "interest_due"), currency),
            new Money(Get<decimal>(rs, "principal_paid"), currency),
            new Money(Get<decimal>(rs, "interest_paid"), currency));

    /// <summary>The column pads to four decimals; <c>12.0000</c> comes back as <c>12</c>.</summary>
    internal static decimal Rate(decimal stored) => stored == 0m ? 0m : stored / 1.0000000000000000000000000000m;

    internal static string StateName(LoanState state) => state.Match(
        draft: _ => "DRAFT",
        active: _ => "ACTIVE",
        delinquent: _ => "DELINQUENT",
        paidInFull: _ => "PAID_IN_FULL",
        closed: _ => "CLOSED");

    internal static DateOnly? StateSince(LoanState state) => state.Match<DateOnly?>(
        draft: _ => null,
        active: a => a.Since,
        delinquent: d => d.Since,
        paidInFull: p => p.On,
        closed: c => c.On);

    internal static int? DaysPastDue(LoanState state) => state.Match<int?>(
        draft: _ => null,
        active: _ => null,
        delinquent: d => d.DaysPastDue,
        paidInFull: _ => null,
        closed: _ => null);

    internal static LoanState State(string name, DateOnly? since, int? daysPastDue) => name switch
    {
        "DRAFT" => new Draft(),
        "ACTIVE" => new Active(since!.Value),
        "DELINQUENT" => new Delinquent(since!.Value, daysPastDue!.Value),
        "PAID_IN_FULL" => new PaidInFull(since!.Value),
        "CLOSED" => new Closed(since!.Value),
        _ => throw new InvalidOperationException("Unknown loan state " + name),
    };

    internal static T Get<T>(NpgsqlDataReader rs, string column) => rs.GetFieldValue<T>(rs.GetOrdinal(column));

    private static T? Nullable<T>(NpgsqlDataReader rs, string column)
        where T : struct
    {
        int ordinal = rs.GetOrdinal(column);
        return rs.IsDBNull(ordinal) ? null : rs.GetFieldValue<T>(ordinal);
    }
}
