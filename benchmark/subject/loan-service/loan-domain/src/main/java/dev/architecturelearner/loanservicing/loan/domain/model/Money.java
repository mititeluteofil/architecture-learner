package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;
import java.util.Objects;

/** Amount in a currency. Never rounds on construction (ADR-0004); only times() rounds. */
public record Money(BigDecimal amount, Currency currency) {

    public Money {
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(currency, "currency");
        BigDecimal normalised = amount.stripTrailingZeros();
        if (normalised.scale() < 0) {
            normalised = normalised.setScale(0);
        }
        if (normalised.scale() > currency.getDefaultFractionDigits()) {
            throw new InvalidAmount("Amount " + amount.toPlainString() + " has more than "
                + currency.getDefaultFractionDigits() + " decimals for " + currency.getCurrencyCode());
        }
        amount = normalised;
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
        return new Money(amount.multiply(factor).setScale(currency.getDefaultFractionDigits(), mode), currency);
    }

    public boolean isPositive() {
        return amount.signum() > 0;
    }

    private void requireSameCurrency(Money other) {
        Objects.requireNonNull(other, "other");
        if (!currency.equals(other.currency)) {
            throw new CurrencyMismatch(currency.getCurrencyCode(), other.currency.getCurrencyCode());
        }
    }
}
