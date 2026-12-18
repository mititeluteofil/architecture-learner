package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.Objects;

/**
 * Non-negative amount in one currency, never rounded: more decimals than the currency has is refused. Payments does
 * no conversion; allocation, and with it any conversion, is the loan's business (ADR-0026).
 */
public record Money(BigDecimal amount, Currency currency) implements Comparable<Money> {

    public Money {
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(currency, "currency");
        if (amount.signum() < 0) {
            throw new InvalidPayment("Amount must not be negative: " + amount);
        }
        int digits = Math.max(currency.getDefaultFractionDigits(), 0);
        if (amount.stripTrailingZeros().scale() > digits) {
            throw new InvalidPayment("Amount " + amount + " has more than " + digits + " decimals for "
                    + currency.getCurrencyCode());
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
            throw new InvalidPayment(currency.getCurrencyCode() + " vs " + other.currency.getCurrencyCode());
        }
    }
}
