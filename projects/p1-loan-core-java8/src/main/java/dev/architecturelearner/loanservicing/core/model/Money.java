package dev.architecturelearner.loanservicing.core.model;

import dev.architecturelearner.loanservicing.core.model.exceptions.CurrencyMismatchException;
import dev.architecturelearner.loanservicing.core.model.exceptions.InvalidOperationException;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;
import java.util.Objects;

import static dev.architecturelearner.loanservicing.core.model.exceptions.InvalidOperationException.NEGATIVE_AMOUNT;
import static dev.architecturelearner.loanservicing.core.model.exceptions.InvalidOperationException.SUBTRACTING_BELOW_ZERO;

/**
 * BigDecimal-backed monetary value for the domain core.
 *
 */
public final class Money implements Comparable<Money> {

    private static final int SCALE = 2;
    private static final RoundingMode ROUNDING_MODE = RoundingMode.HALF_EVEN;
    private final BigDecimal amount;
    private final Currency currency;

    public Money(BigDecimal amount, Currency currency) {
        if (amount != null && amount.signum() < 0) {
            throw new InvalidOperationException(NEGATIVE_AMOUNT);
        }
        this.amount = Objects.requireNonNull(amount, "amount").setScale(SCALE, ROUNDING_MODE);
        this.currency = Objects.requireNonNull(currency, "currency");
    }

    public BigDecimal getAmount() {
        return amount;
    }

    public Currency getCurrency() {
        return currency;
    }

    public Money add(Money other) throws CurrencyMismatchException {
        validateCurrencyMatches(other);

        return new Money(amount.add(other.amount), currency);
    }

    public Money subtract(Money other) throws CurrencyMismatchException, InvalidOperationException {
        validateCurrencyMatches(other);
        if (this.compareTo(other) < 0) {
            throw new InvalidOperationException(SUBTRACTING_BELOW_ZERO);
        }
        return new Money(amount.subtract(other.amount), currency);
    }

    public boolean isZero() {
        return amount.signum() == 0;
    }

    @Override
    public int compareTo(Money other)  throws CurrencyMismatchException {
        validateCurrencyMatches(other);
        return amount.compareTo(other.amount);
    }

    @Override
    public boolean equals(Object other) {
        if (this == other) {
            return true;
        }
        if (!(other instanceof Money)) {
            return false;
        }
        Money money = (Money) other;
        return amount.equals(money.amount) && currency.equals(money.currency);
    }

    @Override
    public int hashCode() {
        return Objects.hash(amount, currency);
    }

    @Override
    public String toString() {
        return currency.getCurrencyCode() + " " + amount;
    }

    private void validateCurrencyMatches(Money other) {
        Objects.requireNonNull(other, "other money instance must not be null");
        if (!getCurrency().equals(other.currency)) {
            throw new CurrencyMismatchException();
        }
    }
}

