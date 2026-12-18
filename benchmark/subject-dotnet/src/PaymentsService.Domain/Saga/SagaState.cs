using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Domain.Saga;

/// <summary>
/// States of the allocation saga (ADR-0023). <c>Received</c> and <c>Applied</c> are entered and left inside one
/// transaction, so they are never stored: <c>Received</c> moves to <c>AwaitingLoan</c> as the command is written,
/// and <c>Applied</c> moves on to <c>Completed</c> or <c>RefundPending</c> as soon as the reply is read.
/// </summary>
public abstract record SagaState
{
    private SagaState()
    {
    }

    /// <summary>The stored name of the state (<c>payment_sagas.state</c>).</summary>
    public abstract string StateName { get; }

    /// <summary>What the saga is doing in this state (<c>payment_sagas.step</c>).</summary>
    public abstract string Step { get; }

    /// <summary>The payment is stored; the command has not been written yet.</summary>
    public sealed record Received : SagaState
    {
        public override string StateName => "RECEIVED";

        public override string Step => "SEND_COMMAND";
    }

    /// <summary>The command is out. <c>Attempts</c> counts the sends so far, the first one included.</summary>
    public sealed record AwaitingLoan(Guid CommandId, int Attempts, DateTimeOffset Deadline) : SagaState
    {
        public override string StateName => "AWAITING_LOAN";

        public override string Step => "AWAIT_REPLY";
    }

    /// <summary>The loan applied part of the payment; settled at once into Completed or RefundPending.</summary>
    public sealed record Applied(Money AppliedAmount, Money Excess) : SagaState
    {
        public override string StateName => "APPLIED";

        public override string Step => "SETTLE";
    }

    /// <summary>
    /// A refund was requested: the excess of an overpayment (<c>Reason</c> is null), or the whole payment because
    /// the loan rejected it (<c>Reason</c> says why, <c>AppliedAmount</c> is zero).
    /// </summary>
    public sealed record RefundPending(Guid RefundId, Money RefundAmount, Money AppliedAmount, RejectionReason? Reason)
        : SagaState
    {
        public bool IsFullRefund => Reason is not null;

        public override string StateName => "REFUND_PENDING";

        public override string Step => "ISSUE_REFUND";
    }

    /// <summary>Everything that had to happen did: the payment was applied, and any excess was refunded.</summary>
    public sealed record Completed(Money AppliedAmount, Money RefundedAmount) : SagaState
    {
        public override string StateName => "COMPLETED";

        public override string Step => "DONE";
    }

    /// <summary>The loan rejected the payment and the whole amount was refunded.</summary>
    public sealed record Refunded(Money RefundedAmount, RejectionReason Reason) : SagaState
    {
        public override string StateName => "REFUNDED";

        public override string Step => "DONE";
    }

    /// <summary>The outcome is unknown or inconsistent and needs a person; an alert was raised.</summary>
    public sealed record Failed(string Cause) : SagaState
    {
        public override string StateName => "FAILED";

        public override string Step => "FAILED";
    }
}
