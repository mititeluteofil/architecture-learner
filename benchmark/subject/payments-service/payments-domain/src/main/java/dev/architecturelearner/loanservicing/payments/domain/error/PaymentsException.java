package dev.architecturelearner.loanservicing.payments.domain.error;

/** Root of the payments domain errors; the {@link #code()} strings are stable API (like ADR-0007 in loan-service). */
public abstract sealed class PaymentsException extends RuntimeException permits InvalidPayment, PaymentNotFound {

    protected PaymentsException(String message) {
        super(message);
    }

    /** Stable, machine-readable error code. */
    public abstract String code();
}
