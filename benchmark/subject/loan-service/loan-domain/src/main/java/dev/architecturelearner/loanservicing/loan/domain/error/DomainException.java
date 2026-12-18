package dev.architecturelearner.loanservicing.loan.domain.error;

/** Sealed root of all domain errors; code() is stable API (ADR-0007). */
public abstract sealed class DomainException extends RuntimeException
        permits ConcurrentModification, CurrencyMismatch, IllegalTransition, InvalidAmount, LoanNotFound {

    private final String code;

    protected DomainException(String code, String message) {
        super(message);
        this.code = code;
    }

    public String code() {
        return code;
    }
}
