using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Domain.Saga;

/// <summary>What can happen to a saga. Replies carry the <c>CommandId</c> they answer; a stale one is ignored.</summary>
public abstract record SagaInput
{
    private SagaInput()
    {
    }

    /// <summary>The payment was stored; send the command.</summary>
    public sealed record Start(Guid CommandId) : SagaInput;

    /// <summary>The loan applied <c>Applied</c> of the payment; <c>Excess</c> is the rest.</summary>
    public sealed record LoanApplied(Guid CommandId, Money Applied, Money Excess) : SagaInput;

    public sealed record LoanRejected(Guid CommandId, RejectionReason Reason) : SagaInput;

    /// <summary>The refund gateway accepted refund <c>RefundId</c>.</summary>
    public sealed record RefundIssued(Guid RefundId) : SagaInput;

    /// <summary>The sweeper found the saga past its deadline.</summary>
    public sealed record TimedOut : SagaInput;
}
