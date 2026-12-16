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

    private Money eur(String amount) {
        return new Money(new BigDecimal(amount), euro);
    }

    @Test
    @DisplayName("money cannot be created without an amount or currency")
    void money_cannot_be_created_without_an_amount_or_currency() {
        assertThatThrownBy(() -> new Money(null, euro)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> new Money(BigDecimal.ONE, null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    @DisplayName("amount with more decimals than the currency allows is rejected, never rounded")
    void amount_with_too_many_decimals_is_rejected() {
        assertThatThrownBy(() -> eur("10.125")).isInstanceOf(InvalidAmount.class);
        assertThatThrownBy(() -> new Money(new BigDecimal("1.5"), Currency.getInstance("JPY")))
                .isInstanceOf(InvalidAmount.class);
    }

    @Test
    @DisplayName("amount with fewer decimals is padded so 10.1 equals 10.10")
    void amount_with_fewer_decimals_is_padded() {
        assertThat(eur("10.1")).isEqualTo(eur("10.10"));
        assertThat(eur("10.1").amount()).isEqualTo(new BigDecimal("10.10"));
        assertThat(eur("10.100").amount()).isEqualTo(new BigDecimal("10.10"));
        assertThat(eur("10").hashCode()).isEqualTo(eur("10.00").hashCode());
    }

    @Test
    @DisplayName("adding money of the same currency sums the amounts")
    void adding_money_of_the_same_currency_sums_the_amounts() {
        Money sum = eur("10.12").plus(eur("10.13"));
        assertThat(sum.amount()).isEqualTo(new BigDecimal("20.25"));
        assertThat(sum.currency()).isEqualTo(euro);
    }

    @Test
    @DisplayName("subtracting money of the same currency yields the difference")
    void subtracting_money_of_the_same_currency_yields_the_difference() {
        assertThat(eur("10.13").minus(eur("10.12")).amount()).isEqualTo(new BigDecimal("0.01"));
    }

    @Test
    @DisplayName("subtracting below zero yields a negative amount")
    void subtracting_below_zero_yields_a_negative_amount() {
        assertThat(eur("10.12").minus(eur("10.13")).amount()).isEqualTo(new BigDecimal("-0.01"));
    }

    @Test
    @DisplayName("arithmetic across different currencies is rejected")
    void arithmetic_across_different_currencies_is_rejected() {
        Money other = new Money(new BigDecimal("10.12"), usd);
        assertThatThrownBy(() -> eur("10.12").plus(other)).isInstanceOf(CurrencyMismatch.class);
        assertThatThrownBy(() -> eur("10.12").minus(other)).isInstanceOf(CurrencyMismatch.class);
    }

    @Test
    @DisplayName("comparing money across different currencies is rejected")
    void comparing_money_across_different_currencies_is_rejected() {
        Money other = new Money(new BigDecimal("10.12"), usd);
        assertThatThrownBy(() -> eur("10.12").compareTo(other)).isInstanceOf(CurrencyMismatch.class);
    }

    @Test
    @DisplayName("compareTo orders money by amount within one currency")
    void compareTo_orders_money_by_amount_within_one_currency() {
        assertThat(eur("10.12").compareTo(eur("10.13"))).isNegative();
        assertThat(eur("10.13").compareTo(eur("10.12"))).isPositive();
        assertThat(eur("10.1").compareTo(eur("10.10"))).isZero();
    }

    @Test
    @DisplayName("isZero and isPositive reflect the amount")
    void isZero_and_isPositive_reflect_the_amount() {
        assertThat(eur("10.12").isZero()).isFalse();
        assertThat(eur("0.00").isZero()).isTrue();
        assertThat(Money.zero(euro).isZero()).isTrue();
        assertThat(eur("0.01").isPositive()).isTrue();
        assertThat(eur("0").isPositive()).isFalse();
        assertThat(eur("-1").isPositive()).isFalse();
    }

    @Test
    @DisplayName("money with same amount but different currency are not equal")
    void money_with_same_amount_but_different_currency_are_not_equal() {
        assertThat(eur("10.12")).isNotEqualTo(new Money(new BigDecimal("10.12"), usd));
    }

    @Test
    @DisplayName("times rounds with the mode passed in")
    void times_rounds_with_the_mode_passed_in() {
        assertThat(eur("10.00").times(new BigDecimal("0.0125"), RoundingMode.HALF_UP).amount())
                .isEqualTo(new BigDecimal("0.13"));
        assertThat(eur("10.00").times(new BigDecimal("0.0125"), RoundingMode.HALF_EVEN).amount())
                .isEqualTo(new BigDecimal("0.12"));
    }

    @Test
    @DisplayName("toString shows currency code and amount")
    void toString_shows_currency_code_and_amount() {
        assertThat(eur("10.12").toString()).contains("EUR").contains("10.12");
    }
}
