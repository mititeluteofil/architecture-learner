using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Domain.Saga;

/// <summary>What can happen to a saga. Closed hierarchy.</summary>
public abstract record SagaInput
{
    private SagaInput()
    {
    }

    /// <summary>The payment was stored; send the command.</summary>
    public sealed record Start(DateTimeOffset Now) : SagaInput;

    /// <summary>loan-service's reply PaymentAppliedToLoan.</summary>
    public sealed record LoanApplied(CommandId CommandId, Money Applied, Money Excess) : SagaInput;

    /// <summary>loan-service's reply PaymentRejectedByLoan.</summary>
    public sealed record LoanRejected(CommandId CommandId, RejectionReason Reason) : SagaInput;

    /// <summary>Internal: the loan took the payment, decide what is left to do.</summary>
    public sealed record Settle : SagaInput;

    /// <summary>The refund worker sent the money back.</summary>
    public sealed record RefundDone : SagaInput;

    /// <summary>The sweeper looked at the saga at this time.</summary>
    public sealed record TimerFired(DateTimeOffset Now) : SagaInput;
}
