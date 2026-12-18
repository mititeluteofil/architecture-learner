package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.time.Instant;
import java.util.UUID;

/**
 * States of the allocation saga (ADR-0023). {@code Received} and {@code Applied} are entered and left inside one
 * transaction, so they are never stored: {@code Received} moves to {@code AwaitingLoan} as the command is written,
 * and {@code Applied} moves on to {@code Completed} or {@code RefundPending} as soon as the reply is read.
 */
public sealed interface SagaState {

    /** The stored name of the state ({@code payment_sagas.state}). */
    String stateName();

    /** What the saga is doing in this state ({@code payment_sagas.step}). */
    String step();

    /** The payment is stored; the command has not been written yet. */
    record Received() implements SagaState {
        @Override
        public String stateName() {
            return "RECEIVED";
        }

        @Override
        public String step() {
            return "SEND_COMMAND";
        }
    }

    /** The command is out. {@code attempts} counts the sends so far, the first one included. */
    record AwaitingLoan(UUID commandId, int attempts, Instant deadline) implements SagaState {
        @Override
        public String stateName() {
            return "AWAITING_LOAN";
        }

        @Override
        public String step() {
            return "AWAIT_REPLY";
        }
    }

    /** The loan applied part of the payment; settled at once into Completed or RefundPending. */
    record Applied(Money applied, Money excess) implements SagaState {
        @Override
        public String stateName() {
            return "APPLIED";
        }

        @Override
        public String step() {
            return "SETTLE";
        }
    }

    /**
     * A refund was requested: the excess of an overpayment ({@code reason} is null), or the whole payment because
     * the loan rejected it ({@code reason} says why, {@code applied} is zero).
     */
    record RefundPending(UUID refundId, Money refundAmount, Money applied, RejectionReason reason)
            implements SagaState {

        public boolean isFullRefund() {
            return reason != null;
        }

        @Override
        public String stateName() {
            return "REFUND_PENDING";
        }

        @Override
        public String step() {
            return "ISSUE_REFUND";
        }
    }

    /** Everything that had to happen did: the payment was applied, and any excess was refunded. */
    record Completed(Money applied, Money refunded) implements SagaState {
        @Override
        public String stateName() {
            return "COMPLETED";
        }

        @Override
        public String step() {
            return "DONE";
        }
    }

    /** The loan rejected the payment and the whole amount was refunded. */
    record Refunded(Money refunded, RejectionReason reason) implements SagaState {
        @Override
        public String stateName() {
            return "REFUNDED";
        }

        @Override
        public String step() {
            return "DONE";
        }
    }

    /** The outcome is unknown or inconsistent and needs a person; an alert was raised. */
    record Failed(String cause) implements SagaState {
        @Override
        public String stateName() {
            return "FAILED";
        }

        @Override
        public String step() {
            return "FAILED";
        }
    }
}
