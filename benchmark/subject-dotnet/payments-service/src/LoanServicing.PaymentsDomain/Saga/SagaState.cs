using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsDomain.Saga;

/// <summary>
/// The states of ADR-0023, a closed set of records. <see cref="Applied"/> is a state the saga only passes through:
/// it is settled in the same transition, never stored.
/// </summary>
public abstract record SagaState
{
    private protected SagaState()
    {
    }

    public bool IsFinal => this is Completed or Refunded or Failed;

    /// <summary>The payment is stored; nothing was sent yet.</summary>
    public sealed record Received : SagaState;

    /// <summary>The command is out. <c>Resends</c> counts the times it was sent again after a timeout.</summary>
    public sealed record AwaitingLoan(int Resends) : SagaState;

    /// <summary>The loan took the payment: <c>AppliedAmount</c> of it, and <c>Excess</c> could not be taken.</summary>
    public sealed record Applied(Money AppliedAmount, Money Excess) : SagaState;

    /// <summary>A refund is owed and not yet made. <c>Failures</c> counts refund attempts that failed.</summary>
    public sealed record RefundPending(RefundReason Reason, int Failures) : SagaState;

    /// <summary>Applied to the loan, any excess refunded.</summary>
    public sealed record Completed : SagaState;

    /// <summary>The loan refused the payment and all of it was refunded.</summary>
    public sealed record Refunded : SagaState;

    /// <summary>Out of retries: a person has to look (an alert was raised). <c>At</c> is the step that failed.</summary>
    public sealed record Failed(Step At) : SagaState;
}
