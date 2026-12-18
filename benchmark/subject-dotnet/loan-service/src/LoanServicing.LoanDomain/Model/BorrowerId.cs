namespace LoanServicing.LoanDomain.Model;

public sealed record BorrowerId(Guid Value)
{
    public override string ToString() => "BorrowerId[value=" + Value + "]";
}
