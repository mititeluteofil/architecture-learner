namespace LoanServicing.LoanDomain.Model;

public sealed record Closed(DateOnly On) : LoanState
{
    internal override string Name => "CLOSED";

    public override T Match<T>(
        Func<Draft, T> draft,
        Func<Active, T> active,
        Func<Delinquent, T> delinquent,
        Func<PaidInFull, T> paidInFull,
        Func<Closed, T> closed) => closed(this);

    public override string ToString() => "Closed[on=" + Iso(On) + "]";
}
