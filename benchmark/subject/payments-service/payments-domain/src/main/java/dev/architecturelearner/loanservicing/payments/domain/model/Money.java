package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.Objects;

/** An amount in a currency. Like the loan domain's Money it never rounds: too many decimals is rejected. */
public record Money(BigDecimal amount, Currency currency) {

    public Money {
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(currency, "currency");
        BigDecimal normalised = amount.stripTrailingZeros();
        if (normalised.scale() < 0) {
            normalised = normalised.setScale(0);
        }
        if (normalised.scale() > currency.getDefaultFractionDigits()) {
            throw new InvalidPayment("Amount " + amount.toPlainString() + " has more than "
                + currency.getDefaultFractionDigits() + " decimals for " + currency.getCurrencyCode());
        }
        amount = normalised;
    }

    public static Money zero(Currency currency) {
        return new Money(BigDecimal.ZERO, currency);
    }

    public boolean isPositive() {
        return amount.signum() > 0;
    }

    public boolean isZero() {
        return amount.signum() == 0;
    }

    public Money minus(Money other) {
        if (!currency.equals(other.currency)) {
            throw new InvalidPayment("Currency mismatch: " + currency + " vs " + other.currency);
        }
        return new Money(amount.subtract(other.amount), currency);
    }
}
