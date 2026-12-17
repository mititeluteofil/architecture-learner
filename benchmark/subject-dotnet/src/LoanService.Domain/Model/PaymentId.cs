namespace LoanServicing.LoanService.Domain.Model;

public sealed record PaymentId(Guid Value)
{
    public override string ToString() => Value.ToString();
}
