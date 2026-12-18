using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Domain.Saga;

/// <summary>What the application layer must do after a transition; the saga itself touches nothing outside memory.</summary>
public abstract record SagaAction
{
    private SagaAction()
    {
    }

    /// <summary>Write <c>ApplyPaymentToLoan</c> to the outbox; a resend carries the same <c>CommandId</c>.</summary>
    public sealed record SendApplyPaymentCommand(Guid CommandId, int Attempt) : SagaAction;

    /// <summary>Record a refund of <c>Amount</c> for the refund worker to issue.</summary>
    public sealed record RequestRefund(Guid RefundId, Money Amount) : SagaAction;

    public sealed record PublishPaymentCompleted(Money Applied, Money Refunded) : SagaAction;

    public sealed record PublishPaymentRefunded(Money Refunded, RejectionReason Reason) : SagaAction;

    public sealed record RaiseFailureAlert(string Cause) : SagaAction;
}
