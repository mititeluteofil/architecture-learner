package dev.architecturelearner.loanservicing.loan.domain.error;

/** Root of the domain error hierarchy (ADR-0007). Each subtype has a stable code. */
public sealed abstract class DomainException extends RuntimeException
        permits CurrencyMismatch, IllegalTransition, InvalidAmount, LoanNotFound {

    protected DomainException(String message) {
        super(message);
    }

    /** Stable machine-readable code; part of the public API. */
    public abstract String code();
}
