package dev.architecturelearner.loanservicing.loan.domain.error;

public final class CurrencyMismatch extends DomainException {
    public CurrencyMismatch(String left, String right) {
        super("currency-mismatch", "Currency mismatch: " + left + " vs " + right);
    }
}
