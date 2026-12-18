package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.Ignored;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.PublishCompleted;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.PublishRefunded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RaiseAlert;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RecordApplication;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RecordRejection;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RequestRefund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.SendApplyCommand;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanApplied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanRejected;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundFailed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundSucceeded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Settle;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Start;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Timeout;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Applied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Completed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Failed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Received;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Refunded;

import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.List;
import java.util.UUID;

/**
 * The payment allocation saga of ADR-0023 as a pure function: a state and an input give the next state and the
 * effects. The whole flow is the one exhaustive {@code switch} in {@link #handle}; a new state does not compile until
 * it is handled. Anything that does not apply (a duplicate or late reply) changes nothing and is reported as
 * {@link Ignored}.
 *
 * <pre>
 * Received      --start-->            AwaitingLoan        send command
 * AwaitingLoan  --applied-->          Applied --> Completed (no excess) | RefundPending (excess)
 * AwaitingLoan  --rejected-->         RefundPending (the whole amount)
 * AwaitingLoan  --timeout-->          AwaitingLoan (resend, same commandId) ... Failed after 3 resends
 * RefundPending --refund succeeds-->  Completed (excess) | Refunded (whole amount)
 * RefundPending --refund fails-->     RefundPending ... Failed after 3 retries
 * </pre>
 */
public final class PaymentAllocationSaga {

    /** A command unanswered for this long is sent again. */
    public static final Duration REPLY_TIMEOUT = Duration.ofMinutes(5);
    public static final int MAX_RESENDS = 3;
    public static final int MAX_REFUND_RETRIES = 3;
    /** A failed refund is retried after this delay, times the number of failures so far. */
    public static final Duration REFUND_RETRY_DELAY = Duration.ofSeconds(30);

    private PaymentAllocationSaga() {}

    public static Transition handle(SagaState state, SagaInput input) {
        Transition transition = switch (state) {
            case Received received -> onReceived(state, input);
            case AwaitingLoan awaiting -> onAwaitingLoan(awaiting, input);
            case Applied applied -> onApplied(applied, input);
            case RefundPending pending -> onRefundPending(pending, input);
            case Completed completed -> ignored(state, input);
            case Refunded refunded -> ignored(state, input);
            case Failed failed -> ignored(state, input);
        };
        if (!(state instanceof Applied) && transition.next() instanceof Applied applied) {
            Transition settled = handle(applied, new Settle());
            return new Transition(settled.next(), concat(transition.effects(), settled.effects()));
        }
        return transition;
    }

    private static Transition onReceived(SagaState state, SagaInput input) {
        return switch (input) {
            case Start start -> new Transition(new AwaitingLoan(0), List.of(new SendApplyCommand()));
            default -> ignored(state, input);
        };
    }

    private static Transition onAwaitingLoan(AwaitingLoan state, SagaInput input) {
        return switch (input) {
            case LoanApplied reply -> new Transition(new Applied(reply.applied(), reply.excess()),
                    List.of(new RecordApplication(reply.applied(), reply.excess())));
            case LoanRejected reply -> new Transition(new RefundPending(RefundReason.REJECTED, 0),
                    List.of(new RecordRejection(reply.reason()), new RequestRefund(RefundReason.REJECTED)));
            case Timeout timeout -> state.resends() < MAX_RESENDS
                    ? new Transition(new AwaitingLoan(state.resends() + 1), List.of(new SendApplyCommand()))
                    : failed(Step.APPLY_TO_LOAN, "No reply from the loan after " + MAX_RESENDS + " resends");
            default -> ignored(state, input);
        };
    }

    private static Transition onApplied(Applied state, SagaInput input) {
        return switch (input) {
            case Settle settle -> state.excess().isZero()
                    ? new Transition(new Completed(), List.of(new PublishCompleted()))
                    : new Transition(new RefundPending(RefundReason.EXCESS, 0),
                            List.of(new RequestRefund(RefundReason.EXCESS)));
            default -> ignored(state, input);
        };
    }

    private static Transition onRefundPending(RefundPending state, SagaInput input) {
        return switch (input) {
            case RefundSucceeded done -> state.reason() == RefundReason.EXCESS
                    ? new Transition(new Completed(), List.of(new PublishCompleted()))
                    : new Transition(new Refunded(), List.of(new PublishRefunded()));
            case RefundFailed failure -> state.failures() < MAX_REFUND_RETRIES
                    ? new Transition(new RefundPending(state.reason(), state.failures() + 1), List.of())
                    : failed(refundStep(state.reason()), "Refund failed " + (MAX_REFUND_RETRIES + 1) + " times");
            default -> ignored(state, input);
        };
    }

    private static Transition failed(Step step, String reason) {
        return new Transition(new Failed(step), List.of(new RaiseAlert(step, reason)));
    }

    private static Transition ignored(SagaState state, SagaInput input) {
        return new Transition(state, List.of(new Ignored(
                input.getClass().getSimpleName() + " does not apply in state " + state.getClass().getSimpleName())));
    }

    private static List<SagaEffect> concat(List<SagaEffect> first, List<SagaEffect> second) {
        return java.util.stream.Stream.concat(first.stream(), second.stream()).toList();
    }

    // ---- what the stored columns hold ----

    public static Step stepOf(SagaState state) {
        return switch (state) {
            case Received received -> Step.APPLY_TO_LOAN;
            case AwaitingLoan awaiting -> Step.APPLY_TO_LOAN;
            case Applied applied -> Step.APPLY_TO_LOAN;
            case RefundPending pending -> refundStep(pending.reason());
            case Completed completed -> Step.DONE;
            case Refunded refunded -> Step.DONE;
            case Failed failed -> failed.at();
        };
    }

    /** Resends while awaiting the loan, failed refunds while a refund is pending, else 0. */
    public static int attemptsOf(SagaState state) {
        return switch (state) {
            case AwaitingLoan awaiting -> awaiting.resends();
            case RefundPending pending -> pending.failures();
            case Received received -> 0;
            case Applied applied -> 0;
            case Completed completed -> 0;
            case Refunded refunded -> 0;
            case Failed failed -> 0;
        };
    }

    public static String nameOf(SagaState state) {
        return switch (state) {
            case Received received -> "RECEIVED";
            case AwaitingLoan awaiting -> "AWAITING_LOAN";
            case Applied applied -> "APPLIED";
            case RefundPending pending -> "REFUND_PENDING";
            case Completed completed -> "COMPLETED";
            case Refunded refunded -> "REFUNDED";
            case Failed failed -> "FAILED";
        };
    }

    /** The inverse of {@link #nameOf}, {@link #stepOf} and {@link #attemptsOf}. {@code APPLIED} is never stored. */
    public static SagaState restore(String name, String step, int attempts) {
        return switch (name) {
            case "RECEIVED" -> new Received();
            case "AWAITING_LOAN" -> new AwaitingLoan(attempts);
            case "REFUND_PENDING" -> new RefundPending(
                    Step.valueOf(step) == Step.REFUND_EXCESS ? RefundReason.EXCESS : RefundReason.REJECTED, attempts);
            case "COMPLETED" -> new Completed();
            case "REFUNDED" -> new Refunded();
            case "FAILED" -> new Failed(Step.valueOf(step));
            default -> throw new IllegalArgumentException("Unknown saga state " + name);
        };
    }

    private static Step refundStep(RefundReason reason) {
        return reason == RefundReason.EXCESS ? Step.REFUND_EXCESS : Step.REFUND_FULL;
    }

    /**
     * How long until the sweeper acts on this state, or null if it never does. A pending refund is due at once,
     * and again after a delay following each failure.
     */
    public static Duration dueIn(SagaState state) {
        return switch (state) {
            case AwaitingLoan awaiting -> REPLY_TIMEOUT;
            case RefundPending pending -> REFUND_RETRY_DELAY.multipliedBy(pending.failures());
            case Received received -> null;
            case Applied applied -> null;
            case Completed completed -> null;
            case Refunded refunded -> null;
            case Failed failed -> null;
        };
    }

    /**
     * The id of the command a step sends. It depends only on the saga and the step, so a resend repeats it and the
     * loan's inbox drops the duplicate, although every send is a new message with a new envelope id (ADR-0024).
     */
    public static UUID commandId(SagaId saga, Step step) {
        return UUID.nameUUIDFromBytes((saga.value() + ":" + step).getBytes(StandardCharsets.UTF_8));
    }

}
