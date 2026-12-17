package dev.architecturelearner.loanservicing.payments.domain.error;

/** Root of the payments domain errors; each subtype has a stable code (ADR-0007, ADR-0014). */
public sealed abstract class DomainException extends RuntimeException permits InvalidPayment, PaymentNotFound {

    protected DomainException(String message) {
        super(message);
    }

    public abstract String code();
}
