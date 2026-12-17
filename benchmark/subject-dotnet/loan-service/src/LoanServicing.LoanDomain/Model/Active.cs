namespace LoanServicing.LoanDomain.Model;

public sealed record Active(DateOnly Since) : LoanState
{
    internal override string Name => "ACTIVE";

    public override T Match<T>(
        Func<Draft, T> draft,
        Func<Active, T> active,
        Func<Delinquent, T> delinquent,
        Func<PaidInFull, T> paidInFull,
        Func<Closed, T> closed) => active(this);

    public override string ToString() => "Active[since=" + Iso(Since) + "]";
}
