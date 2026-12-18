namespace LoanServicing.PaymentsDomain.Model;

public sealed record SagaId(Guid Value)
{
    public static SagaId NewId() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
