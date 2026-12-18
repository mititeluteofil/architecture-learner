using System.Security.Cryptography;
using System.Text;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Domain.Saga;

/// <summary>
/// The orchestrated saga that applies one payment to a loan (ADR-0023). The whole flow is <see cref="Handle"/>:
/// one switch over the closed <see cref="SagaState"/> hierarchy.
/// <code>
/// Received --Start--> AwaitingLoan --LoanApplied(excess 0)--> Applied --> Completed
///                          |        --LoanApplied(excess>0)-> Applied --> RefundPending --RefundIssued--> Completed
///                          |        --LoanRejected-----------------------> RefundPending --RefundIssued--> Refunded
///                          +--TimedOut--> AwaitingLoan (same command, resent) ... after the last resend --> Failed
/// </code>
/// Every other combination, such as a duplicate or late reply, is ignored. The saga only decides; the actions it
/// returns are carried out by the application layer in the same transaction that stores the new state.
/// </summary>
public sealed class PaymentAllocationSaga
{
    private PaymentAllocationSaga(Guid id, Guid paymentId, Guid loanId, Money amount, SagaState state, long version)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(state);
        Id = id;
        PaymentId = paymentId;
        LoanId = loanId;
        Amount = amount;
        State = state;
        Version = version;
    }

    public Guid Id { get; }

    public Guid PaymentId { get; }

    public Guid LoanId { get; }

    public Money Amount { get; }

    public SagaState State { get; private set; }

    /// <summary>The version this saga was loaded with; the repository saves only if the stored one still equals it.</summary>
    public long Version { get; }

    /// <summary>A new saga for a payment, in <c>Received</c>; version 0 means never saved.</summary>
    public static PaymentAllocationSaga Start(Guid paymentId, Guid loanId, Money amount) =>
        new(Guid.NewGuid(), paymentId, loanId, amount, new SagaState.Received(), 0);

    public static PaymentAllocationSaga Reconstitute(
        Guid id, Guid paymentId, Guid loanId, Money amount, SagaState state, long version) =>
        new(id, paymentId, loanId, amount, state, version);

    /// <summary>
    /// A saga has at most one refund, so its id follows from the saga's: a repeated request is the same refund.
    /// Name-based UUID version 3 (MD5) of <c>refund:&lt;sagaId&gt;</c>, byte-identical to Java's nameUUIDFromBytes.
    /// </summary>
    public static Guid RefundIdOf(Guid sagaId)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("refund:" + sagaId.ToString("D")));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash, bigEndian: true);
    }

    public Transition Handle(SagaInput input, DateTimeOffset now, SagaPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(policy);
        return State switch
        {
            SagaState.Received => WhenReceived(input, now, policy),
            SagaState.AwaitingLoan awaiting => WhenAwaitingLoan(awaiting, input, now, policy),
            // Never stored, but if one is found the only thing left to do is to settle it.
            SagaState.Applied applied => Settle(applied),
            SagaState.RefundPending pending => WhenRefundPending(pending, input),
            SagaState.Completed or SagaState.Refunded or SagaState.Failed => Transition.Ignored(),
            _ => throw new InvalidOperationException($"Unhandled saga state {State}"),
        };
    }

    private Transition WhenReceived(SagaInput input, DateTimeOffset now, SagaPolicy policy)
    {
        if (input is not SagaInput.Start start)
        {
            return Transition.Ignored();
        }

        State = new SagaState.AwaitingLoan(start.CommandId, 1, now + policy.Timeout);
        return Transition.Of(new SagaAction.SendApplyPaymentCommand(start.CommandId, 1));
    }

    private Transition WhenAwaitingLoan(
        SagaState.AwaitingLoan awaiting, SagaInput input, DateTimeOffset now, SagaPolicy policy) =>
        input switch
        {
            SagaInput.LoanApplied reply when reply.CommandId != awaiting.CommandId => Transition.Ignored(),
            SagaInput.LoanApplied reply => OnLoanApplied(reply),
            SagaInput.LoanRejected reply when reply.CommandId != awaiting.CommandId => Transition.Ignored(),
            SagaInput.LoanRejected reply => RequestRefund(Amount, Money.Zero(Amount.Currency), reply.Reason),
            SagaInput.TimedOut => OnTimeout(awaiting, now, policy),
            _ => Transition.Ignored(),
        };

    private Transition OnLoanApplied(SagaInput.LoanApplied reply)
    {
        var consistent = reply.Applied.Currency.Equals(Amount.Currency)
            && reply.Excess.Currency.Equals(Amount.Currency)
            && reply.Applied.Amount >= 0m
            && reply.Excess.Amount >= 0m
            && reply.Applied.Plus(reply.Excess).Equals(Amount);
        if (!consistent)
        {
            return Fail($"Loan replied applied {reply.Applied} and excess {reply.Excess} for a payment of {Amount}");
        }

        var applied = new SagaState.Applied(reply.Applied, reply.Excess);
        State = applied;
        return Settle(applied);
    }

    /// <summary>Applied is transient: it becomes Completed, or RefundPending when there is an excess to give back.</summary>
    private Transition Settle(SagaState.Applied applied)
    {
        if (applied.Excess.IsZero)
        {
            var none = Money.Zero(Amount.Currency);
            State = new SagaState.Completed(applied.AppliedAmount, none);
            return Transition.Of(new SagaAction.PublishPaymentCompleted(applied.AppliedAmount, none));
        }

        return RequestRefund(applied.Excess, applied.AppliedAmount, null);
    }

    private Transition RequestRefund(Money refundAmount, Money applied, RejectionReason? reason)
    {
        var refundId = RefundIdOf(Id);
        State = new SagaState.RefundPending(refundId, refundAmount, applied, reason);
        return Transition.Of(new SagaAction.RequestRefund(refundId, refundAmount));
    }

    private Transition OnTimeout(SagaState.AwaitingLoan awaiting, DateTimeOffset now, SagaPolicy policy)
    {
        if (now < awaiting.Deadline)
        {
            return Transition.Ignored();
        }

        // Attempts counts sends: the first send plus up to MaxResends resends.
        if (awaiting.Attempts <= policy.MaxResends)
        {
            var attempt = awaiting.Attempts + 1;
            State = new SagaState.AwaitingLoan(awaiting.CommandId, attempt, now + policy.Timeout);
            return Transition.Of(new SagaAction.SendApplyPaymentCommand(awaiting.CommandId, attempt));
        }

        return Fail($"No reply from loan-service after {awaiting.Attempts} attempts");
    }

    private Transition WhenRefundPending(SagaState.RefundPending pending, SagaInput input)
    {
        if (input is not SagaInput.RefundIssued issued || issued.RefundId != pending.RefundId)
        {
            return Transition.Ignored();
        }

        if (pending.IsFullRefund)
        {
            State = new SagaState.Refunded(pending.RefundAmount, pending.Reason!.Value);
            return Transition.Of(new SagaAction.PublishPaymentRefunded(pending.RefundAmount, pending.Reason.Value));
        }

        State = new SagaState.Completed(pending.AppliedAmount, pending.RefundAmount);
        return Transition.Of(new SagaAction.PublishPaymentCompleted(pending.AppliedAmount, pending.RefundAmount));
    }

    private Transition Fail(string cause)
    {
        State = new SagaState.Failed(cause);
        return Transition.Of(new SagaAction.RaiseFailureAlert(cause));
    }
}
