package dev.architecturelearner.loanservicing.payments.domain.error;

/** Sealed root of payments-service errors; code() is stable API, like the loan-service codes (ADR-0007). */
public abstract sealed class DomainException extends RuntimeException
        permits InvalidPayment, PaymentNotFound, IdempotencyConflict, DuplicateIdempotencyKey,
                SagaConcurrentModification {

    private final String code;

    protected DomainException(String code, String message) {
        super(message);
        this.code = code;
    }

    public String code() {
        return code;
    }
}
