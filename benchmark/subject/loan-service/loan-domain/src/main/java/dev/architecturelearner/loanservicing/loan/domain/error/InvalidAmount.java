package dev.architecturelearner.loanservicing.loan.domain.error;

public final class InvalidAmount extends DomainException {
    public InvalidAmount(String message) {
        super("invalid-amount", message);
    }
}
