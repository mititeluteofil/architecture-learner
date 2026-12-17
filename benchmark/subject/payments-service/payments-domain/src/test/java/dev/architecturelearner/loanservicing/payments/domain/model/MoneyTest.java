package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class MoneyTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Currency JPY = Currency.getInstance("JPY");

    @Test
    void padsMissingDecimalsSoEqualAmountsAreEqual() {
        assertThat(new Money(new BigDecimal("10.1"), EUR)).isEqualTo(new Money(new BigDecimal("10.10"), EUR));
        assertThat(new Money(new BigDecimal("10.1"), EUR).amount().toPlainString()).isEqualTo("10.10");
    }

    @Test
    void neverRoundsAnAmountWithTooManyDecimals() {
        assertThatThrownBy(() -> new Money(new BigDecimal("10.001"), EUR)).isInstanceOf(InvalidPayment.class);
        assertThatThrownBy(() -> new Money(new BigDecimal("10.5"), JPY)).isInstanceOf(InvalidPayment.class);
        assertThat(new Money(new BigDecimal("10"), JPY).amount().toPlainString()).isEqualTo("10");
    }

    @Test
    void addsAndSubtractsInTheSameCurrencyOnly() {
        Money a = new Money(new BigDecimal("80.00"), EUR);
        Money b = new Money(new BigDecimal("20.00"), EUR);
        assertThat(a.plus(b)).isEqualTo(new Money(new BigDecimal("100.00"), EUR));
        assertThat(a.minus(b)).isEqualTo(new Money(new BigDecimal("60.00"), EUR));
        assertThatThrownBy(() -> a.plus(new Money(new BigDecimal("1"), JPY))).isInstanceOf(InvalidPayment.class);
        assertThatThrownBy(() -> a.compareTo(new Money(new BigDecimal("1"), JPY))).isInstanceOf(InvalidPayment.class);
    }

    @Test
    void knowsItsSign() {
        assertThat(Money.zero(EUR).isZero()).isTrue();
        assertThat(Money.zero(EUR).isPositive()).isFalse();
        assertThat(new Money(new BigDecimal("0.01"), EUR).isPositive()).isTrue();
    }
}
