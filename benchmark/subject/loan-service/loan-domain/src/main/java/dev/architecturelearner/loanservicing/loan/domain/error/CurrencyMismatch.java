package dev.architecturelearner.loanservicing.loan.domain.error;

import java.util.Currency;

/** Two {@code Money} values of different currencies were combined (ADR-0001). */
public final class CurrencyMismatch extends DomainException {

    public static final String CODE = "currency-mismatch";

    private final Currency expected;
    private final Currency actual;

    public CurrencyMismatch(Currency expected, Currency actual) {
        super("Currency mismatch: expected " + expected + " but got " + actual);
        this.expected = expected;
        this.actual = actual;
    }

    public Currency expected() {
        return expected;
    }

    public Currency actual() {
        return actual;
    }

    @Override
    public String code() {
        return CODE;
    }
}
