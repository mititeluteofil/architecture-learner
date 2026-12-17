namespace LoanServicing.LoanDomain.Model;

public sealed record PaymentId(Guid Value)
{
    public static PaymentId NewId() => new(Guid.NewGuid());

    public override string ToString() => "PaymentId[value=" + Value + "]";
}
