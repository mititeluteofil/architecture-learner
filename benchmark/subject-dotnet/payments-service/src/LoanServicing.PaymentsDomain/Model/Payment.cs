using LoanServicing.PaymentsDomain.Error;

namespace LoanServicing.PaymentsDomain.Model;

/// <summary>
/// Money received for a loan. <c>Applied</c> and <c>Excess</c> are set from the loan's reply; <c>Rejection</c>
/// when the loan refused it. Where the allocation stands is the saga's business, not the payment's.
/// </summary>
public sealed record Payment
{
    public Payment(PaymentId id, LoanId loanId, Money amount, DateOnly receivedOn, Money? applied, Money? excess,
        RejectionReason? rejection)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(loanId);
        ArgumentNullException.ThrowIfNull(amount);
        Id = id;
        LoanId = loanId;
        Amount = amount;
        ReceivedOn = receivedOn;
        Applied = applied;
        Excess = excess;
        Rejection = rejection;
    }

    public PaymentId Id { get; }

    public LoanId LoanId { get; }

    public Money Amount { get; }

    public DateOnly ReceivedOn { get; }

    public Money? Applied { get; }

    public Money? Excess { get; }

    public RejectionReason? Rejection { get; }

    public static Payment Receive(PaymentId id, LoanId loanId, Money amount, DateOnly receivedOn)
    {
        if (!amount.IsPositive())
        {
            throw new InvalidPayment("A payment must be positive");
        }

        return new Payment(id, loanId, amount, receivedOn, null, null, null);
    }

    public Payment WithApplication(Money applied, Money excess) =>
        new(Id, LoanId, Amount, ReceivedOn, applied, excess, null);

    public Payment WithRejection(RejectionReason reason) =>
        new(Id, LoanId, Amount, ReceivedOn, null, null, reason);

    /// <summary>What a refund of this payment returns: the excess, or the whole amount if the loan took nothing.</summary>
    public Money RefundAmount(RefundReason reason) => reason switch
    {
        RefundReason.EXCESS => Excess ?? Money.Zero(Amount.Currency),
        RefundReason.REJECTED => Amount,
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };
}
