namespace LoanServicing.Loans.Domain.Model;

/// <summary>Closed hierarchy: the private constructor means no subtype can exist outside this type.</summary>
public abstract record LoanState
{
    private LoanState()
    {
    }

    public sealed record Draft : LoanState;

    public sealed record Active(DateOnly Since) : LoanState;

    public sealed record Delinquent(DateOnly Since, int DaysPastDue) : LoanState;

    public sealed record PaidInFull(DateOnly On) : LoanState;

    public sealed record Closed(DateOnly On) : LoanState;
}
