using System.Diagnostics;
using System.Globalization;
using LoanServicing.LoanService.Domain.Model;
using Npgsql;

namespace LoanServicing.LoanService.Adapter.Persistence;

/// <summary>Hand-written mapping between the <c>loans</c>/<c>installments</c> rows and the aggregate (ADR-0017).</summary>
internal static class LoanRowMapper
{
    internal const string DraftName = "DRAFT";
    internal const string ActiveName = "ACTIVE";
    internal const string DelinquentName = "DELINQUENT";
    internal const string PaidInFullName = "PAID_IN_FULL";
    internal const string ClosedName = "CLOSED";

    /// <summary>Columns of <c>loans</c> read back; the installments come from a second query.</summary>
    internal sealed record Header(
        Guid Id, Guid BorrowerId, decimal Principal, Currency Currency, decimal AnnualRate, int TermMonths,
        string State, DateOnly? StateSince, int? DaysPastDue, long Version);

    internal static Header ReadHeader(NpgsqlDataReader rs) => new(
        rs.GetGuid(rs.GetOrdinal("id")),
        rs.GetGuid(rs.GetOrdinal("borrower_id")),
        rs.GetDecimal(rs.GetOrdinal("principal_amount")),
        Currency.Of(rs.GetString(rs.GetOrdinal("currency")).Trim()),
        rs.GetDecimal(rs.GetOrdinal("annual_rate")),
        rs.GetInt32(rs.GetOrdinal("term_months")),
        rs.GetString(rs.GetOrdinal("state")),
        NullableDate(rs, "state_since"),
        NullableInt(rs, "days_past_due"),
        rs.GetInt64(rs.GetOrdinal("version")));

    internal static Installment ReadInstallment(NpgsqlDataReader rs, Currency currency) => new(
        rs.GetInt32(rs.GetOrdinal("number")),
        rs.GetFieldValue<DateOnly>(rs.GetOrdinal("due_date")),
        new Money(rs.GetDecimal(rs.GetOrdinal("principal_due")), currency),
        new Money(rs.GetDecimal(rs.GetOrdinal("interest_due")), currency),
        new Money(rs.GetDecimal(rs.GetOrdinal("principal_paid")), currency),
        new Money(rs.GetDecimal(rs.GetOrdinal("interest_paid")), currency));

    internal static Loan ToLoan(Header row, IReadOnlyList<Installment> installments) =>
        Loan.Reconstitute(
            new LoanId(row.Id),
            new BorrowerId(row.BorrowerId),
            new Money(row.Principal, row.Currency),
            new InterestRate(RateFromColumn(row.AnnualRate)),
            new Term(row.TermMonths),
            new RepaymentSchedule(installments),
            State(row),
            row.Version);

    /// <summary>The column has 4 decimals; the domain value was entered without the padding (6, not 6.0000).</summary>
    internal static decimal RateFromColumn(decimal stored) => StripTrailingZeros(stored);

    /// <summary>Postgres would round a longer rate silently, so such a rate is a client error instead.</summary>
    internal static decimal RateForColumn(decimal rate)
    {
        if (StripTrailingZeros(rate).Scale > 4)
        {
            throw new ArgumentException(
                "Interest rate has more than 4 decimals: " + rate.ToString(CultureInfo.InvariantCulture), nameof(rate));
        }

        return rate;
    }

    internal static string StateName(LoanState state) => state switch
    {
        Draft => DraftName,
        Active => ActiveName,
        Delinquent => DelinquentName,
        PaidInFull => PaidInFullName,
        Closed => ClosedName,
        _ => throw new UnreachableException(),
    };

    internal static DateOnly? StateSince(LoanState state) => state switch
    {
        Draft => null,
        Active a => a.Since,
        Delinquent d => d.Since,
        PaidInFull p => p.On,
        Closed c => c.On,
        _ => throw new UnreachableException(),
    };

    internal static int? DaysPastDue(LoanState state) => state is Delinquent d ? d.DaysPastDue : null;

    private static LoanState State(Header row) => row.State switch
    {
        DraftName => new Draft(),
        ActiveName => new Active(RequireSince(row)),
        DelinquentName => new Delinquent(RequireSince(row), row.DaysPastDue ?? throw new InvalidOperationException(
            $"Loan {row.Id} is DELINQUENT without days_past_due")),
        PaidInFullName => new PaidInFull(RequireSince(row)),
        ClosedName => new Closed(RequireSince(row)),
        _ => throw new InvalidOperationException($"Unknown loan state '{row.State}' for loan {row.Id}"),
    };

    private static DateOnly RequireSince(Header row) =>
        row.StateSince ?? throw new InvalidOperationException($"Loan {row.Id} in state {row.State} has no state_since");

    /// <summary>Decimal normalisation: dividing by 1.000…0 (28 zeros) drops the trailing zeros.</summary>
    private static decimal StripTrailingZeros(decimal value) => value / 1.0000000000000000000000000000m;

    private static DateOnly? NullableDate(NpgsqlDataReader rs, string column)
    {
        var i = rs.GetOrdinal(column);
        return rs.IsDBNull(i) ? null : rs.GetFieldValue<DateOnly>(i);
    }

    private static int? NullableInt(NpgsqlDataReader rs, string column)
    {
        var i = rs.GetOrdinal(column);
        return rs.IsDBNull(i) ? null : rs.GetInt32(i);
    }
}
