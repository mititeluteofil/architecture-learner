using System.Security.Cryptography;
using System.Text;
using LoanServicing.PaymentsDomain.Model;
using static LoanServicing.PaymentsDomain.Saga.SagaEffect;
using static LoanServicing.PaymentsDomain.Saga.SagaInput;
using static LoanServicing.PaymentsDomain.Saga.SagaState;

namespace LoanServicing.PaymentsDomain.Saga;

/// <summary>
/// The payment allocation saga of ADR-0023 as a pure function: a state and an input give the next state and the
/// effects. The whole flow is the one <c>switch</c> in <see cref="Handle"/>. Anything that does not apply (a duplicate
/// or late reply) changes nothing and is reported as <see cref="SagaEffect.Ignored"/>.
/// <code>
/// Received      --start-->            AwaitingLoan        send command
/// AwaitingLoan  --applied-->          Applied --> Completed (no excess) | RefundPending (excess)
/// AwaitingLoan  --rejected-->         RefundPending (the whole amount)
/// AwaitingLoan  --timeout-->          AwaitingLoan (resend, same commandId) ... Failed after 3 resends
/// RefundPending --refund succeeds-->  Completed (excess) | Refunded (whole amount)
/// RefundPending --refund fails-->     RefundPending ... Failed after 3 retries
/// </code>
/// </summary>
public static class PaymentAllocationSaga
{
    /// <summary>A command unanswered for this long is sent again.</summary>
    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromMinutes(5);

    public const int MaxResends = 3;

    public const int MaxRefundRetries = 3;

    /// <summary>A failed refund is retried after this delay, times the number of failures so far.</summary>
    public static readonly TimeSpan RefundRetryDelay = TimeSpan.FromSeconds(30);

    public static Transition Handle(SagaState state, SagaInput input)
    {
        Transition transition = state switch
        {
            Received => OnReceived(state, input),
            AwaitingLoan awaiting => OnAwaitingLoan(awaiting, input),
            Applied applied => OnApplied(applied, input),
            RefundPending pending => OnRefundPending(pending, input),
            Completed or Refunded or Failed => Ignored(state, input),
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
        if (state is not Applied && transition.Next is Applied passing)
        {
            Transition settled = Handle(passing, new Settle());
            return new Transition(settled.Next, [.. transition.Effects, .. settled.Effects]);
        }

        return transition;
    }

    private static Transition OnReceived(SagaState state, SagaInput input) => input switch
    {
        Start => new Transition(new AwaitingLoan(0), [new SendApplyCommand()]),
        _ => Ignored(state, input),
    };

    private static Transition OnAwaitingLoan(AwaitingLoan state, SagaInput input) => input switch
    {
        LoanApplied reply => new Transition(new Applied(reply.AppliedAmount, reply.Excess),
            [new RecordApplication(reply.AppliedAmount, reply.Excess)]),
        LoanRejected reply => new Transition(new RefundPending(RefundReason.REJECTED, 0),
            [new RecordRejection(reply.Reason), new RequestRefund(RefundReason.REJECTED)]),
        SagaInput.Timeout => state.Resends < MaxResends
            ? new Transition(new AwaitingLoan(state.Resends + 1), [new SendApplyCommand()])
            : Fail(Step.APPLY_TO_LOAN, "No reply from the loan after " + MaxResends + " resends"),
        _ => Ignored(state, input),
    };

    private static Transition OnApplied(Applied state, SagaInput input) => input switch
    {
        Settle => state.Excess.IsZero()
            ? new Transition(new Completed(), [new PublishCompleted()])
            : new Transition(new RefundPending(RefundReason.EXCESS, 0), [new RequestRefund(RefundReason.EXCESS)]),
        _ => Ignored(state, input),
    };

    private static Transition OnRefundPending(RefundPending state, SagaInput input) => input switch
    {
        RefundSucceeded => state.Reason == RefundReason.EXCESS
            ? new Transition(new Completed(), [new PublishCompleted()])
            : new Transition(new Refunded(), [new PublishRefunded()]),
        RefundFailed => state.Failures < MaxRefundRetries
            ? new Transition(new RefundPending(state.Reason, state.Failures + 1), [])
            : Fail(RefundStep(state.Reason), "Refund failed " + (MaxRefundRetries + 1) + " times"),
        _ => Ignored(state, input),
    };

    private static Transition Fail(Step step, string reason) =>
        new(new Failed(step), [new RaiseAlert(step, reason)]);

    private static Transition Ignored(SagaState state, SagaInput input) =>
        new(state, [new Ignored(input.GetType().Name + " does not apply in state " + state.GetType().Name)]);

    // ---- what the stored columns hold ----

    public static Step StepOf(SagaState state) => state switch
    {
        Received or AwaitingLoan or Applied => Step.APPLY_TO_LOAN,
        RefundPending pending => RefundStep(pending.Reason),
        Completed or Refunded => Step.DONE,
        Failed failed => failed.At,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>Resends while awaiting the loan, failed refunds while a refund is pending, else 0.</summary>
    public static int AttemptsOf(SagaState state) => state switch
    {
        AwaitingLoan awaiting => awaiting.Resends,
        RefundPending pending => pending.Failures,
        Received or Applied or Completed or Refunded or Failed => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    public static string NameOf(SagaState state) => state switch
    {
        Received => "RECEIVED",
        AwaitingLoan => "AWAITING_LOAN",
        Applied => "APPLIED",
        RefundPending => "REFUND_PENDING",
        Completed => "COMPLETED",
        Refunded => "REFUNDED",
        Failed => "FAILED",
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>The inverse of <see cref="NameOf"/>, <see cref="StepOf"/> and <see cref="AttemptsOf"/>. <c>APPLIED</c> is never stored.</summary>
    public static SagaState Restore(string name, string step, int attempts) => name switch
    {
        "RECEIVED" => new Received(),
        "AWAITING_LOAN" => new AwaitingLoan(attempts),
        "REFUND_PENDING" => new RefundPending(
            Enum.Parse<Step>(step) == Step.REFUND_EXCESS ? RefundReason.EXCESS : RefundReason.REJECTED, attempts),
        "COMPLETED" => new Completed(),
        "REFUNDED" => new Refunded(),
        "FAILED" => new Failed(Enum.Parse<Step>(step)),
        _ => throw new ArgumentException("Unknown saga state " + name),
    };

    private static Step RefundStep(RefundReason reason) =>
        reason == RefundReason.EXCESS ? Step.REFUND_EXCESS : Step.REFUND_FULL;

    /// <summary>
    /// How long until the sweeper acts on this state, or null if it never does. A pending refund is due at once,
    /// and again after a delay following each failure.
    /// </summary>
    public static TimeSpan? DueIn(SagaState state) => state switch
    {
        AwaitingLoan => ReplyTimeout,
        RefundPending pending => RefundRetryDelay * pending.Failures,
        Received or Applied or Completed or Refunded or Failed => null,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>
    /// The id of the command a step sends. It depends only on the saga and the step, so a resend repeats it and the
    /// loan's inbox drops the duplicate, although every send is a new message with a new envelope id (ADR-0024).
    /// A name-based UUID (version 3, MD5) like Java's <c>UUID.nameUUIDFromBytes</c>.
    /// </summary>
    public static Guid CommandId(SagaId saga, Step step)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes(saga.Value + ":" + step));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash, bigEndian: true);
    }
}
