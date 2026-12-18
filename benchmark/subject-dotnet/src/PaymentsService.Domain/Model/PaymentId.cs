namespace LoanServicing.PaymentsService.Domain.Model;

/// <summary>Payment identity: a time-ordered UUID version 7.</summary>
public sealed record PaymentId(Guid Value)
{
    public static PaymentId NewId() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
