namespace LoanServicing.LoanService.Domain.Model;

public sealed record BorrowerId(Guid Value)
{
    public override string ToString() => Value.ToString();
}
