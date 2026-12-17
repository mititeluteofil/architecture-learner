package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.PublishPaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.PublishPaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.RaiseFailureAlert;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.RequestRefund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.SendApplyPaymentCommand;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanApplied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanRejected;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundIssued;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Start;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.TimedOut;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Applied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Completed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Failed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Received;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Refunded;

import java.nio.charset.StandardCharsets;
import java.time.Instant;
import java.util.Objects;
import java.util.UUID;

/**
 * The orchestrated saga that applies one payment to a loan (ADR-0023). The whole flow is {@link #handle}: one
 * exhaustive {@code switch} over the sealed {@link SagaState}, with no {@code default}, so a new state does not
 * compile until it is handled.
 *
 * <pre>
 * Received --Start--> AwaitingLoan --LoanApplied(excess 0)--> Applied --> Completed
 *                          |        --LoanApplied(excess>0)-> Applied --> RefundPending --RefundIssued--> Completed
 *                          |        --LoanRejected-----------------------> RefundPending --RefundIssued--> Refunded
 *                          +--TimedOut--> AwaitingLoan (same command, resent) ... after the last resend --> Failed
 * </pre>
 * Every other combination, such as a duplicate or late reply, is ignored. The saga only decides; the actions it
 * returns are carried out by the application layer in the same transaction that stores the new state.
 */
public final class PaymentAllocationSaga {

    private final UUID id;
    private final UUID paymentId;
    private final UUID loanId;
    private final Money amount;
    private SagaState state;
    private final long version;

    private PaymentAllocationSaga(UUID id, UUID paymentId, UUID loanId, Money amount, SagaState state, long version) {
        this.id = Objects.requireNonNull(id, "id");
        this.paymentId = Objects.requireNonNull(paymentId, "paymentId");
        this.loanId = Objects.requireNonNull(loanId, "loanId");
        this.amount = Objects.requireNonNull(amount, "amount");
        this.state = Objects.requireNonNull(state, "state");
        this.version = version;
    }

    /** A new saga for a payment, in {@code Received}; version 0 means never saved. */
    public static PaymentAllocationSaga start(UUID paymentId, UUID loanId, Money amount) {
        return new PaymentAllocationSaga(UUID.randomUUID(), paymentId, loanId, amount, new Received(), 0);
    }

    public static PaymentAllocationSaga reconstitute(UUID id, UUID paymentId, UUID loanId, Money amount,
                                                     SagaState state, long version) {
        return new PaymentAllocationSaga(id, paymentId, loanId, amount, state, version);
    }

    /** A saga has at most one refund, so its id follows from the saga's: a repeated request is the same refund. */
    public static UUID refundIdOf(UUID sagaId) {
        return UUID.nameUUIDFromBytes(("refund:" + sagaId).getBytes(StandardCharsets.UTF_8));
    }

    public Transition handle(SagaInput input, Instant now, SagaPolicy policy) {
        Objects.requireNonNull(input, "input");
        Objects.requireNonNull(now, "now");
        Objects.requireNonNull(policy, "policy");
        return switch (state) {
            case Received received -> whenReceived(input, now, policy);
            case AwaitingLoan awaiting -> whenAwaitingLoan(awaiting, input, now, policy);
            // Never stored, but if one is found the only thing left to do is to settle it.
            case Applied applied -> settle(applied);
            case RefundPending pending -> whenRefundPending(pending, input);
            case Completed completed -> Transition.ignored();
            case Refunded refunded -> Transition.ignored();
            case Failed failed -> Transition.ignored();
        };
    }

    private Transition whenReceived(SagaInput input, Instant now, SagaPolicy policy) {
        if (!(input instanceof Start start)) {
            return Transition.ignored();
        }
        state = new AwaitingLoan(start.commandId(), 1, now.plus(policy.timeout()));
        return Transition.of(new SendApplyPaymentCommand(start.commandId(), 1));
    }

    private Transition whenAwaitingLoan(AwaitingLoan awaiting, SagaInput input, Instant now, SagaPolicy policy) {
        return switch (input) {
            case LoanApplied reply when !reply.commandId().equals(awaiting.commandId()) -> Transition.ignored();
            case LoanApplied reply -> onLoanApplied(reply);
            case LoanRejected reply when !reply.commandId().equals(awaiting.commandId()) -> Transition.ignored();
            case LoanRejected reply -> requestRefund(amount, Money.zero(amount.currency()), reply.reason());
            case TimedOut timedOut -> onTimeout(awaiting, now, policy);
            case Start start -> Transition.ignored();
            case RefundIssued refund -> Transition.ignored();
        };
    }

    private Transition onLoanApplied(LoanApplied reply) {
        boolean consistent = reply.applied().currency().equals(amount.currency())
                && reply.excess().currency().equals(amount.currency())
                && reply.applied().amount().signum() >= 0
                && reply.excess().amount().signum() >= 0
                && reply.applied().plus(reply.excess()).equals(amount);
        if (!consistent) {
            return fail("Loan replied applied " + reply.applied() + " and excess " + reply.excess()
                    + " for a payment of " + amount);
        }
        state = new Applied(reply.applied(), reply.excess());
        return settle((Applied) state);
    }

    /** Applied is transient: it becomes Completed, or RefundPending when there is an excess to give back. */
    private Transition settle(Applied applied) {
        if (applied.excess().isZero()) {
            Money none = Money.zero(amount.currency());
            state = new Completed(applied.applied(), none);
            return Transition.of(new PublishPaymentCompleted(applied.applied(), none));
        }
        return requestRefund(applied.excess(), applied.applied(), null);
    }

    private Transition requestRefund(Money refundAmount, Money applied, RejectionReason reason) {
        UUID refundId = refundIdOf(id);
        state = new RefundPending(refundId, refundAmount, applied, reason);
        return Transition.of(new RequestRefund(refundId, refundAmount));
    }

    private Transition onTimeout(AwaitingLoan awaiting, Instant now, SagaPolicy policy) {
        if (now.isBefore(awaiting.deadline())) {
            return Transition.ignored();
        }
        // attempts counts sends: the first send plus up to maxResends resends.
        if (awaiting.attempts() <= policy.maxResends()) {
            int attempt = awaiting.attempts() + 1;
            state = new AwaitingLoan(awaiting.commandId(), attempt, now.plus(policy.timeout()));
            return Transition.of(new SendApplyPaymentCommand(awaiting.commandId(), attempt));
        }
        return fail("No reply from loan-service after " + awaiting.attempts() + " attempts");
    }

    private Transition whenRefundPending(RefundPending pending, SagaInput input) {
        if (!(input instanceof RefundIssued issued) || !issued.refundId().equals(pending.refundId())) {
            return Transition.ignored();
        }
        if (pending.isFullRefund()) {
            state = new Refunded(pending.refundAmount(), pending.reason());
            return Transition.of(new PublishPaymentRefunded(pending.refundAmount(), pending.reason()));
        }
        state = new Completed(pending.applied(), pending.refundAmount());
        return Transition.of(new PublishPaymentCompleted(pending.applied(), pending.refundAmount()));
    }

    private Transition fail(String cause) {
        state = new Failed(cause);
        return Transition.of(new RaiseFailureAlert(cause));
    }

    public UUID id() {
        return id;
    }

    public UUID paymentId() {
        return paymentId;
    }

    public UUID loanId() {
        return loanId;
    }

    public Money amount() {
        return amount;
    }

    public SagaState state() {
        return state;
    }

    /** The version this saga was loaded with; the repository saves only if the stored one still equals it. */
    public long version() {
        return version;
    }
}
