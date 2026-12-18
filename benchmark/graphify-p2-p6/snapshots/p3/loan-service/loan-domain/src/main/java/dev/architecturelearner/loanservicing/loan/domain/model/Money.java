package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;
import java.util.Objects;

/** Non-negative monetary value. Never rounds silently; only {@link #times} rounds (ADR-0004). */
public record Money(BigDecimal amount, Currency currency) implements Comparable<Money> {

    public Money {
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(currency, "currency");
        if (amount.signum() < 0) {
            throw new InvalidAmount("Amount must not be negative: " + amount);
        }
        int digits = Math.max(currency.getDefaultFractionDigits(), 0);
        if (amount.stripTrailingZeros().scale() > digits) {
            throw new InvalidAmount("Amount " + amount + " has more than " + digits
                    + " decimals for " + currency.getCurrencyCode());
        }
        amount = amount.setScale(digits);
    }

    public static Money zero(Currency currency) {
        return new Money(BigDecimal.ZERO, currency);
    }

    public Money plus(Money other) {
        requireSameCurrency(other);
        return new Money(amount.add(other.amount), currency);
    }

    public Money minus(Money other) {
        requireSameCurrency(other);
        return new Money(amount.subtract(other.amount), currency);
    }

    public Money times(BigDecimal factor, RoundingMode mode) {
        Objects.requireNonNull(factor, "factor");
        Objects.requireNonNull(mode, "mode");
        int digits = Math.max(currency.getDefaultFractionDigits(), 0);
        return new Money(amount.multiply(factor).setScale(digits, mode), currency);
    }

    /** Converts at {@code rate} (target units per source unit), rounding to the target's minor unit (ADR-0001). */
    public Money convertTo(Currency target, BigDecimal rate, RoundingMode mode) {
        Objects.requireNonNull(target, "target");
        Objects.requireNonNull(rate, "rate");
        Objects.requireNonNull(mode, "mode");
        if (rate.signum() <= 0) {
            throw new InvalidAmount("Exchange rate must be positive: " + rate);
        }
        int digits = Math.max(target.getDefaultFractionDigits(), 0);
        return new Money(amount.multiply(rate).setScale(digits, mode), target);
    }

    public boolean isZero() {
        return amount.signum() == 0;
    }

    public boolean isPositive() {
        return amount.signum() > 0;
    }

    @Override
    public int compareTo(Money other) {
        requireSameCurrency(other);
        return amount.compareTo(other.amount);
    }

    private void requireSameCurrency(Money other) {
        Objects.requireNonNull(other, "other");
        if (!currency.equals(other.currency)) {
            throw new CurrencyMismatch(currency.getCurrencyCode() + " vs " + other.currency.getCurrencyCode());
        }
    }
}
