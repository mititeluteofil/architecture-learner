namespace LoanServicing.PaymentsDomain.Model;

/// <summary>Payment identity: a UUID version 7, so ids sort by time.</summary>
public sealed record PaymentId(Guid Value)
{
    public static PaymentId NewId() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
