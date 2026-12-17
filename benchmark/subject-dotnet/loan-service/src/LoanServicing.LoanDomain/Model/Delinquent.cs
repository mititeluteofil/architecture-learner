namespace LoanServicing.LoanDomain.Model;

public sealed record Delinquent(DateOnly Since, int DaysPastDue) : LoanState
{
    internal override string Name => "DELINQUENT";

    public override T Match<T>(
        Func<Draft, T> draft,
        Func<Active, T> active,
        Func<Delinquent, T> delinquent,
        Func<PaidInFull, T> paidInFull,
        Func<Closed, T> closed) => delinquent(this);

    public override string ToString() => "Delinquent[since=" + Iso(Since) + ", daysPastDue=" + DaysPastDue + "]";
}
