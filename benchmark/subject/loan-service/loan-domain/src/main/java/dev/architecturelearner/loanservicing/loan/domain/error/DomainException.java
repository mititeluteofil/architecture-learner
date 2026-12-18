package dev.architecturelearner.loanservicing.loan.domain.error;

/**
 * Root of the domain errors (ADR-0007). The {@link #code()} strings are stable API.
 */
public abstract sealed class DomainException extends RuntimeException
        permits CurrencyMismatch, IllegalTransition, InvalidAmount, LoanNotFound {

    protected DomainException(String message) {
        super(message);
    }

    /** Stable, machine-readable error code. */
    public abstract String code();
}
