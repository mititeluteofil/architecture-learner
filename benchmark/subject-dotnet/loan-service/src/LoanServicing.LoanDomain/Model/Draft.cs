namespace LoanServicing.LoanDomain.Model;

public sealed record Draft : LoanState
{
    internal override string Name => "DRAFT";

    public override T Match<T>(
        Func<Draft, T> draft,
        Func<Active, T> active,
        Func<Delinquent, T> delinquent,
        Func<PaidInFull, T> paidInFull,
        Func<Closed, T> closed) => draft(this);

    public override string ToString() => "Draft[]";
}
