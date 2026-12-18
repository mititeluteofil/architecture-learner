using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsDomain.Saga;

/// <summary>What the application must do for a transition. The saga decides; it does no I/O (ADR-0023).</summary>
public abstract record SagaEffect
{
    private protected SagaEffect()
    {
    }

    /// <summary>Send <c>ApplyPaymentToLoan</c>, with the same <c>commandId</c> every time.</summary>
    public sealed record SendApplyCommand : SagaEffect;

    public sealed record RecordApplication(Money AppliedAmount, Money Excess) : SagaEffect;

    public sealed record RecordRejection(RejectionReason Reason) : SagaEffect;

    /// <summary>Create the refund and publish <c>RefundRequested</c>.</summary>
    public sealed record RequestRefund(RefundReason Reason) : SagaEffect;

    public sealed record PublishCompleted : SagaEffect;

    public sealed record PublishRefunded : SagaEffect;

    /// <summary>The saga gave up at <c>Step</c>.</summary>
    public sealed record RaiseAlert(Step Step, string Reason) : SagaEffect;

    /// <summary>The input does not apply in this state (a duplicate or late reply): nothing changes, but it is logged.</summary>
    public sealed record Ignored(string Reason) : SagaEffect;
}
