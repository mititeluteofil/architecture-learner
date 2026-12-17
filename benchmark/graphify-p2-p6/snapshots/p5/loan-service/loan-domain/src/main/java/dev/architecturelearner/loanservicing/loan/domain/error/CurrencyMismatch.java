package dev.architecturelearner.loanservicing.loan.domain.error;

public final class CurrencyMismatch extends DomainException {
    public CurrencyMismatch(String message) {
        super(message);
    }

    @Override
    public String code() {
        return "currency-mismatch";
    }
}
