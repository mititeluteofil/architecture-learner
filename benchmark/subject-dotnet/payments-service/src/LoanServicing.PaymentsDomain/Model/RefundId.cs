namespace LoanServicing.PaymentsDomain.Model;

public sealed record RefundId(Guid Value)
{
    public static RefundId NewId() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
