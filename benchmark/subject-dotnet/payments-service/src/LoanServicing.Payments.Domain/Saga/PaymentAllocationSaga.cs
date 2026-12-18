using System.Diagnostics;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Domain.Saga;

/// <summary>
/// The saga that applies a received payment to a loan (ADR-0023): immutable, no I/O. Handle returns the next saga
/// and the effects for the application layer to run.
/// <code>
/// Received --Start--> AwaitingLoan --LoanApplied, no excess--> Applied --> Completed
///                          |        --LoanApplied, excess----> Applied --> RefundPending(EXCESS) --> Completed
///                          |        --LoanRejected-----------> RefundPending(REJECTED) ------------> Refunded
///                          +--timeout--> resend (same command id), after the last resend --> Failed
/// Failed: a late reply is honoured like a reply in AwaitingLoan.
/// </code>
/// Replies for another command id, repeated replies and inputs that make no sense in the current state are ignored.
/// Attempts counts resends; Applied/Excess/Rejection record what loan-service said.
/// </summary>
public sealed record PaymentAllocationSaga(
    SagaId Id,
    PaymentId PaymentId,
    LoanId LoanId,
    Money Amount,
    CommandId CommandId,
    SagaState State,
    int Attempts,
    DateTimeOffset? Deadline,
    long Version,
    Money? Applied,
    Money? Excess,
    RejectionReason? Rejection,
    string? Failure)
{
    /// <summary>A new saga for a payment, in Received. The command id is fixed here and kept for every resend.</summary>
    public static PaymentAllocationSaga Begin(PaymentId paymentId, LoanId loanId, Money amount) =>
        new(SagaId.NewId(), paymentId, loanId, amount, CommandId.NewId(), new SagaState.Received(),
            0, null, 0, null, null, null, null);

    public Transition Handle(SagaInput input) => Handle(input, SagaPolicy.Default);

    public Transition Handle(SagaInput input, SagaPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(input);
        return State switch
        {
            SagaState.Received => OnReceived(input, policy),
            SagaState.AwaitingLoan => OnAwaitingLoan(input, policy),
            SagaState.Applied => OnApplied(input),
            SagaState.RefundPending pending => OnRefundPending(pending, input),
            SagaState.Completed => Transition.Ignored(this),
            SagaState.Refunded => Transition.Ignored(this),
            SagaState.Failed => OnReply(input),
            _ => throw new UnreachableException(),
        };
    }

    /// <summary>The same saga with the version the repository stored it under.</summary>
    public PaymentAllocationSaga WithVersion(long newVersion) => this with { Version = newVersion };

    private Transition OnReceived(SagaInput input, SagaPolicy policy)
    {
        if (input is SagaInput.Start start)
        {
            return Transition.To(With(new SagaState.AwaitingLoan(), 0, start.Now + policy.Timeout),
                new SagaEffect.SendCommand());
        }

        return Transition.Ignored(this);
    }

    private Transition OnAwaitingLoan(SagaInput input, SagaPolicy policy)
    {
        if (input is SagaInput.TimerFired timer)
        {
            return OnTimeout(timer.Now, policy);
        }

        return OnReply(input);
    }

    private Transition OnTimeout(DateTimeOffset now, SagaPolicy policy)
    {
        if (Deadline is null || now < Deadline)
        {
            return Transition.Ignored(this);
        }

        if (Attempts < policy.MaxResends)
        {
            return Transition.To(With(new SagaState.AwaitingLoan(), Attempts + 1, now + policy.Timeout),
                new SagaEffect.SendCommand());
        }

        var reason = $"No reply from loan-service after {Attempts} resend(s)";
        var failed = this with { State = new SagaState.Failed(), Deadline = null, Failure = reason };
        return Transition.To(failed, new SagaEffect.GiveUp(reason));
    }

    // A reply in AwaitingLoan or, honoured late, in Failed. Anything for another command is not ours.
    private Transition OnReply(SagaInput input)
    {
        if (input is SagaInput.LoanApplied applied && applied.CommandId == CommandId)
        {
            var loanTookIt = this with
            {
                State = new SagaState.Applied(),
                Deadline = null,
                Applied = applied.Applied,
                Excess = applied.Excess,
                Rejection = null,
            };
            return loanTookIt.Settle();
        }

        if (input is SagaInput.LoanRejected rejected && rejected.CommandId == CommandId)
        {
            var refused = this with
            {
                State = new SagaState.RefundPending(RefundCause.REJECTED),
                Deadline = null,
                Applied = null,
                Excess = null,
                Rejection = rejected.Reason,
            };
            return Transition.To(refused, new SagaEffect.RequestRefund(Amount, RefundCause.REJECTED));
        }

        return Transition.Ignored(this);
    }

    private Transition OnApplied(SagaInput input) =>
        input is SagaInput.Settle ? Settle() : Transition.Ignored(this);

    // Applied: complete if the loan took everything, otherwise refund the excess first.
    private Transition Settle()
    {
        if (Excess!.IsPositive)
        {
            return Transition.To(With(new SagaState.RefundPending(RefundCause.EXCESS), Attempts, null),
                new SagaEffect.RequestRefund(Excess, RefundCause.EXCESS));
        }

        return Transition.To(With(new SagaState.Completed(), Attempts, null),
            new SagaEffect.PublishCompleted(Applied!, Excess));
    }

    private Transition OnRefundPending(SagaState.RefundPending pending, SagaInput input)
    {
        if (input is not SagaInput.RefundDone)
        {
            return Transition.Ignored(this);
        }

        return pending.Cause switch
        {
            RefundCause.EXCESS => Transition.To(With(new SagaState.Completed(), Attempts, null),
                new SagaEffect.PublishCompleted(Applied!, Excess!)),
            RefundCause.REJECTED => Transition.To(With(new SagaState.Refunded(), Attempts, null),
                new SagaEffect.PublishRefunded(Amount, Rejection!.Value)),
            _ => throw new UnreachableException(),
        };
    }

    private PaymentAllocationSaga With(SagaState newState, int newAttempts, DateTimeOffset? newDeadline) =>
        this with { State = newState, Attempts = newAttempts, Deadline = newDeadline };
}
