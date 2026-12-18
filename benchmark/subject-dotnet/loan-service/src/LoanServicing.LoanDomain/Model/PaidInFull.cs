namespace LoanServicing.LoanDomain.Model;

public sealed record PaidInFull(DateOnly On) : LoanState
{
    internal override string Name => "PAID_IN_FULL";

    public override T Match<T>(
        Func<Draft, T> draft,
        Func<Active, T> active,
        Func<Delinquent, T> delinquent,
        Func<PaidInFull, T> paidInFull,
        Func<Closed, T> closed) => paidInFull(this);

    public override string ToString() => "PaidInFull[on=" + Iso(On) + "]";
}
