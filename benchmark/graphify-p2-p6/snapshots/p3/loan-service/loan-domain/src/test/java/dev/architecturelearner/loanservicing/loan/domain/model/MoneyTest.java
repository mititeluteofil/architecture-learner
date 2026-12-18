package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class MoneyTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final Currency JPY = Currency.getInstance("JPY");

    static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    @Test
    void rejectsNulls() {
        assertThatThrownBy(() -> new Money(null, EUR)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> new Money(BigDecimal.ONE, null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    void rejectsNegativeAmount() {
        assertThatThrownBy(() -> eur("-0.01")).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void rejectsTooManyDecimalsInsteadOfRounding() {
        assertThatThrownBy(() -> eur("10.125")).isInstanceOf(InvalidAmount.class);
        assertThatThrownBy(() -> new Money(new BigDecimal("1.5"), JPY)).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void padsFewerDecimals() {
        assertThat(eur("10.1")).isEqualTo(eur("10.10"));
        assertThat(eur("10.1").amount().scale()).isEqualTo(2);
        assertThat(eur("10.100").amount()).isEqualTo(new BigDecimal("10.10"));
    }

    @Test
    void plusAndMinus() {
        assertThat(eur("10.00").plus(eur("2.50"))).isEqualTo(eur("12.50"));
        assertThat(eur("10.00").minus(eur("2.50"))).isEqualTo(eur("7.50"));
        assertThat(eur("1.00").minus(eur("1.00")).isZero()).isTrue();
    }

    @Test
    void minusBelowZeroIsInvalidAmount() {
        assertThatThrownBy(() -> eur("1.00").minus(eur("1.01"))).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void currencyMismatch() {
        Money usd = new Money(BigDecimal.ONE, USD);
        assertThatThrownBy(() -> eur("1").plus(usd)).isInstanceOf(CurrencyMismatch.class);
        assertThatThrownBy(() -> eur("1").minus(usd)).isInstanceOf(CurrencyMismatch.class);
        assertThatThrownBy(() -> eur("1").compareTo(usd)).isInstanceOf(CurrencyMismatch.class);
    }

    @Test
    void zeroAndPositive() {
        assertThat(Money.zero(EUR).isZero()).isTrue();
        assertThat(Money.zero(EUR).isPositive()).isFalse();
        assertThat(eur("0.01").isPositive()).isTrue();
    }

    @Test
    void compareToIgnoresNothingAfterNormalisation() {
        assertThat(eur("10.1").compareTo(eur("10.10"))).isZero();
        assertThat(eur("10.00").compareTo(eur("10.01"))).isNegative();
        assertThat(eur("10.02").compareTo(eur("10.01"))).isPositive();
    }

    @Test
    void equalityAndHashCode() {
        assertThat(eur("10.1")).hasSameHashCodeAs(eur("10.10"));
        assertThat(eur("1")).isNotEqualTo(new Money(BigDecimal.ONE, USD));
    }

    @Test
    void timesRoundsWithGivenMode() {
        assertThat(eur("0.05").times(new BigDecimal("0.5"), RoundingMode.HALF_UP)).isEqualTo(eur("0.03"));
        assertThat(eur("0.05").times(new BigDecimal("0.5"), RoundingMode.HALF_EVEN)).isEqualTo(eur("0.02"));
    }

    @Test
    void timesNegativeFactorIsInvalidAmount() {
        assertThatThrownBy(() -> eur("1").times(new BigDecimal("-1"), RoundingMode.HALF_UP))
                .isInstanceOf(InvalidAmount.class);
    }

    @Test
    void toStringShowsCurrencyAndAmount() {
        assertThat(eur("10.1").toString()).contains("EUR").contains("10.10");
    }
}
