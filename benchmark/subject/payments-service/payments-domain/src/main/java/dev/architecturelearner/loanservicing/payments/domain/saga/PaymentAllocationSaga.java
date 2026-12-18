package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanApplied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanRejected;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundDone;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Settle;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Start;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.TimerFired;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Applied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Completed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Failed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Received;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Refunded;

import java.time.Instant;
import java.util.Objects;

/**
 * The saga that applies a received payment to a loan (ADR-0023): immutable, no I/O. {@link #handle} returns the
 * next saga and the effects for the application layer to run.
 *
 * <pre>
 * Received --Start--> AwaitingLoan --LoanApplied, no excess--> Applied --> Completed
 *                          |        --LoanApplied, excess----> Applied --> RefundPending(EXCESS) --> Completed
 *                          |        --LoanRejected-----------> RefundPending(REJECTED) ------------> Refunded
 *                          +--timeout--> resend (same command id), after the last resend --> Failed
 * Failed: a late reply is honoured like a reply in AwaitingLoan.
 * </pre>
 *
 * Replies for another command id, repeated replies and inputs that make no sense in the current state are ignored.
 * {@code attempts} counts resends; {@code applied}/{@code excess}/{@code rejection} record what loan-service said.
 */
public record PaymentAllocationSaga(SagaId id, PaymentId paymentId, LoanId loanId, Money amount, CommandId commandId,
                                    SagaState state, int attempts, Instant deadline, long version, Money applied,
                                    Money excess, RejectionReason rejection, String failure) {

    public PaymentAllocationSaga {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(loanId, "loanId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(commandId, "commandId");
        Objects.requireNonNull(state, "state");
    }

    /** A new saga for a payment, in {@link Received}. The command id is fixed here and kept for every resend. */
    public static PaymentAllocationSaga begin(PaymentId paymentId, LoanId loanId, Money amount) {
        return new PaymentAllocationSaga(SagaId.newId(), paymentId, loanId, amount, CommandId.newId(), new Received(),
            0, null, 0, null, null, null, null);
    }

    public Transition handle(SagaInput input) {
        return handle(input, SagaPolicy.DEFAULT);
    }

    public Transition handle(SagaInput input, SagaPolicy policy) {
        Objects.requireNonNull(input, "input");
        return switch (state) {
            case Received r -> onReceived(input, policy);
            case AwaitingLoan a -> onAwaitingLoan(input, policy);
            case Applied a -> onApplied(input);
            case RefundPending p -> onRefundPending(p, input);
            case Completed c -> Transition.ignored(this);
            case Refunded r -> Transition.ignored(this);
            case Failed f -> onReply(input);
        };
    }

    private Transition onReceived(SagaInput input, SagaPolicy policy) {
        if (input instanceof Start start) {
            return Transition.to(with(new AwaitingLoan(), 0, start.now().plus(policy.timeout())),
                new SagaEffect.SendCommand());
        }
        return Transition.ignored(this);
    }

    private Transition onAwaitingLoan(SagaInput input, SagaPolicy policy) {
        if (input instanceof TimerFired timer) {
            return onTimeout(timer.now(), policy);
        }
        return onReply(input);
    }

    private Transition onTimeout(Instant now, SagaPolicy policy) {
        if (deadline == null || now.isBefore(deadline)) {
            return Transition.ignored(this);
        }
        if (attempts < policy.maxResends()) {
            return Transition.to(with(new AwaitingLoan(), attempts + 1, now.plus(policy.timeout())),
                new SagaEffect.SendCommand());
        }
        String reason = "No reply from loan-service after " + attempts + " resend(s)";
        PaymentAllocationSaga failed = new PaymentAllocationSaga(id, paymentId, loanId, amount, commandId,
            new Failed(), attempts, null, version, applied, excess, rejection, reason);
        return Transition.to(failed, new SagaEffect.GiveUp(reason));
    }

    /** A reply in AwaitingLoan or, honoured late, in Failed. Anything for another command is not ours. */
    private Transition onReply(SagaInput input) {
        if (input instanceof LoanApplied reply && reply.commandId().equals(commandId)) {
            PaymentAllocationSaga loanTookIt = new PaymentAllocationSaga(id, paymentId, loanId, amount, commandId,
                new Applied(), attempts, null, version, reply.applied(), reply.excess(), null, failure);
            return loanTookIt.settle();
        }
        if (input instanceof LoanRejected reply && reply.commandId().equals(commandId)) {
            PaymentAllocationSaga refused = new PaymentAllocationSaga(id, paymentId, loanId, amount, commandId,
                new RefundPending(RefundCause.REJECTED), attempts, null, version, null, null, reply.reason(), failure);
            return Transition.to(refused, new SagaEffect.RequestRefund(amount, RefundCause.REJECTED));
        }
        return Transition.ignored(this);
    }

    private Transition onApplied(SagaInput input) {
        if (input instanceof Settle) {
            return settle();
        }
        return Transition.ignored(this);
    }

    /** Applied: complete if the loan took everything, otherwise refund the excess first. */
    private Transition settle() {
        if (excess.isPositive()) {
            return Transition.to(with(new RefundPending(RefundCause.EXCESS), attempts, null),
                new SagaEffect.RequestRefund(excess, RefundCause.EXCESS));
        }
        return Transition.to(with(new Completed(), attempts, null), new SagaEffect.PublishCompleted(applied, excess));
    }

    private Transition onRefundPending(RefundPending pending, SagaInput input) {
        if (!(input instanceof RefundDone)) {
            return Transition.ignored(this);
        }
        return switch (pending.cause()) {
            case EXCESS -> Transition.to(with(new Completed(), attempts, null),
                new SagaEffect.PublishCompleted(applied, excess));
            case REJECTED -> Transition.to(with(new Refunded(), attempts, null),
                new SagaEffect.PublishRefunded(amount, rejection));
        };
    }

    private PaymentAllocationSaga with(SagaState newState, int newAttempts, Instant newDeadline) {
        return new PaymentAllocationSaga(id, paymentId, loanId, amount, commandId, newState, newAttempts, newDeadline,
            version, applied, excess, rejection, failure);
    }

    /** The same saga with the version the repository stored it under. */
    public PaymentAllocationSaga withVersion(long newVersion) {
        return new PaymentAllocationSaga(id, paymentId, loanId, amount, commandId, state, attempts, deadline,
            newVersion, applied, excess, rejection, failure);
    }
}
