using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsDomain.Saga;

/// <summary>What can happen to a saga. Replies are matched to the saga's command before they get here.</summary>
public abstract record SagaInput
{
    private protected SagaInput()
    {
    }

    public sealed record Start : SagaInput;

    public sealed record LoanApplied(Money AppliedAmount, Money Excess) : SagaInput;

    public sealed record LoanRejected(RejectionReason Reason) : SagaInput;

    /// <summary>No reply within the deadline.</summary>
    public sealed record Timeout : SagaInput;

    public sealed record RefundSucceeded : SagaInput;

    public sealed record RefundFailed : SagaInput;

    /// <summary>Internal: settles <see cref="SagaState.Applied"/>.</summary>
    public sealed record Settle : SagaInput;
}
