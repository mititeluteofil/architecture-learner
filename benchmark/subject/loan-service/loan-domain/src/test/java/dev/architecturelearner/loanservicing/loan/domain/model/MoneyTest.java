package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Money value object")
class MoneyTest {

    Currency euro = Currency.getInstance("EUR");
    Currency usd = Currency.getInstance("USD");

    Money eur(String amount) {
        return new Money(new BigDecimal(amount), euro);
    }

    @Test
    @DisplayName("money cannot be created without an amount or currency")
    void money_cannot_be_created_without_an_amount_or_currency() {
        assertThatThrownBy(() -> new Money(null, euro)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> new Money(BigDecimal.ONE, null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    @DisplayName("an amount with more decimals than the currency allows is rejected, never rounded")
    void too_many_decimals_is_rejected() {
        assertThatThrownBy(() -> eur("10.125")).isInstanceOf(InvalidAmount.class);
        assertThat(eur("10.100").amount()).isEqualByComparingTo("10.1");
        assertThatThrownBy(() -> new Money(new BigDecimal("1.5"), Currency.getInstance("JPY")))
            .isInstanceOf(InvalidAmount.class);
    }

    @Test
    @DisplayName("trailing zeros are normalised so equal amounts are equal")
    void equal_regardless_of_input_scale() {
        assertThat(eur("10.1")).isEqualTo(eur("10.10")).hasSameHashCodeAs(eur("10.10"));
        assertThat(eur("100")).isEqualTo(eur("100.00"));
    }

    @Test
    @DisplayName("adding money of the same currency sums the amounts")
    void plus_sums() {
        assertThat(eur("10.12").plus(eur("10.13"))).isEqualTo(eur("20.25"));
    }

    @Test
    @DisplayName("subtracting money of the same currency yields the difference")
    void minus_yields_difference() {
        assertThat(eur("10.13").minus(eur("10.12"))).isEqualTo(eur("0.01"));
    }

    @Test
    @DisplayName("arithmetic across different currencies is rejected")
    void arithmetic_across_currencies_is_rejected() {
        Money other = new Money(BigDecimal.ONE, usd);
        assertThatThrownBy(() -> eur("1").plus(other)).isInstanceOf(CurrencyMismatch.class);
        assertThatThrownBy(() -> eur("1").minus(other)).isInstanceOf(CurrencyMismatch.class);
    }

    @Test
    @DisplayName("times rounds with the supplied mode")
    void times_rounds_with_mode() {
        assertThat(eur("10").times(new BigDecimal("0.125"), RoundingMode.HALF_EVEN)).isEqualTo(eur("1.25"));
        assertThat(eur("1").times(new BigDecimal("2.345"), RoundingMode.HALF_UP)).isEqualTo(eur("2.35"));
        assertThat(eur("1").times(new BigDecimal("2.345"), RoundingMode.HALF_EVEN)).isEqualTo(eur("2.34"));
    }

    @Test
    @DisplayName("zero and isPositive")
    void zero_and_is_positive() {
        assertThat(Money.zero(euro).isPositive()).isFalse();
        assertThat(eur("0.01").isPositive()).isTrue();
        assertThat(eur("-0.01").isPositive()).isFalse();
    }

    @Test
    @DisplayName("money with same amount but different currency are not equal")
    void different_currency_not_equal() {
        assertThat(eur("10")).isNotEqualTo(new Money(BigDecimal.TEN, usd));
    }
}
