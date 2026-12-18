using LoanServicing.PaymentsService.Domain.Error;

namespace LoanServicing.PaymentsService.Domain.Model;

/// <summary>Money received for a loan. The amount must be positive; what happens to it is the saga's business.</summary>
public sealed record Payment
{
    public PaymentId Id { get; }

    public Guid LoanId { get; }

    public Money Amount { get; }

    public DateOnly ReceivedOn { get; }

    public Payment(PaymentId id, Guid loanId, Money amount, DateOnly receivedOn)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(amount);
        if (!amount.IsPositive)
        {
            throw new InvalidPayment($"Payment must be positive but was {amount}");
        }

        Id = id;
        LoanId = loanId;
        Amount = amount;
        ReceivedOn = receivedOn;
    }

    public static Payment Receive(Guid loanId, Money amount, DateOnly receivedOn) =>
        new(PaymentId.NewId(), loanId, amount, receivedOn);
}
