using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Domain.Saga;

/// <summary>What the application layer must do after a transition. The saga itself performs no I/O. Closed hierarchy.</summary>
public abstract record SagaEffect
{
    private SagaEffect()
    {
    }

    /// <summary>Send (or resend) the ApplyPaymentToLoan command with the saga's command id.</summary>
    public sealed record SendCommand : SagaEffect;

    /// <summary>Create the refund for the excess, or for the whole payment.</summary>
    public sealed record RequestRefund(Money Amount, RefundCause Cause) : SagaEffect;

    /// <summary>Publish PaymentCompleted.</summary>
    public sealed record PublishCompleted(Money Applied, Money Refunded) : SagaEffect;

    /// <summary>Publish PaymentRefunded.</summary>
    public sealed record PublishRefunded(Money Refunded, RejectionReason Reason) : SagaEffect;

    /// <summary>Raise the alert and publish PaymentFailed.</summary>
    public sealed record GiveUp(string Reason) : SagaEffect;
}
