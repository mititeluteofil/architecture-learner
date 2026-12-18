package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;

/**
 * Where a payment is in its allocation saga (ADR-0023). Sealed, so {@link PaymentAllocationSaga#handle} is one
 * exhaustive switch and a new state does not compile until it is handled.
 */
public sealed interface SagaState {

    /** Stored in {@code payment_sagas.state}. */
    String code();

    /** Stored in {@code payment_sagas.step}: the state with its detail, for the one state that has detail. */
    default String step() {
        return code();
    }

    /** The payment is stored; the command to loan-service is not sent yet. */
    record Received() implements SagaState {
        @Override
        public String code() {
            return "RECEIVED";
        }
    }

    /** The command is out; waiting for loan-service's reply. The only state a timeout acts on. */
    record AwaitingLoan() implements SagaState {
        @Override
        public String code() {
            return "AWAITING_LOAN";
        }
    }

    /** The loan took (some of) the payment; the saga decides between completing and refunding the excess. */
    record Applied() implements SagaState {
        @Override
        public String code() {
            return "APPLIED";
        }
    }

    /** A refund was requested (the excess, or all of the payment) and is not issued yet. */
    record RefundPending(RefundCause cause) implements SagaState {
        @Override
        public String code() {
            return "REFUND_PENDING";
        }

        @Override
        public String step() {
            return "REFUND_" + cause.name();
        }
    }

    /** Applied in full, or applied with the excess refunded. */
    record Completed() implements SagaState {
        @Override
        public String code() {
            return "COMPLETED";
        }
    }

    /** The loan refused the payment and all of it went back. */
    record Refunded() implements SagaState {
        @Override
        public String code() {
            return "REFUNDED";
        }
    }

    /** No reply after every resend. A reply that still arrives is honoured, so no money stays stuck. */
    record Failed() implements SagaState {
        @Override
        public String code() {
            return "FAILED";
        }
    }

    /** Rebuilds the state from the stored {@code state} and {@code step} columns. */
    static SagaState of(String code, String step) {
        return switch (code) {
            case "RECEIVED" -> new Received();
            case "AWAITING_LOAN" -> new AwaitingLoan();
            case "APPLIED" -> new Applied();
            case "REFUND_PENDING" -> new RefundPending(RefundCause.valueOf(step.substring("REFUND_".length())));
            case "COMPLETED" -> new Completed();
            case "REFUNDED" -> new Refunded();
            case "FAILED" -> new Failed();
            default -> throw new IllegalArgumentException("Unknown saga state " + code);
        };
    }
}
