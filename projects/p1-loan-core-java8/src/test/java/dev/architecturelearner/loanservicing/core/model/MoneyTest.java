package dev.architecturelearner.loanservicing.core.model;

import dev.architecturelearner.loanservicing.core.model.exceptions.CurrencyMismatchException;
import dev.architecturelearner.loanservicing.core.model.exceptions.InvalidOperationException;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.util.Currency;

import static org.junit.jupiter.api.Assertions.*;

@DisplayName("Money value object")
class MoneyTest {

    Currency euro = Currency.getInstance("EUR");
    Currency usd = Currency.getInstance("USD");

    @Test
    @DisplayName("money cannot be created without an amount or currency")
    void money_cannot_be_created_without_an_amount_or_currency() {
        assertThrows(NullPointerException.class, () -> new Money(
            null, euro));
        assertThrows(NullPointerException.class, () -> new Money(
            BigDecimal.ONE, null));
    }

    @Test
    @DisplayName("amount is normalised to two decimal places using half even rounding")
    void amount_is_normalised_to_two_decimal_places_using_half_even_rounding() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        assertEquals(new BigDecimal("10.12"), money.getAmount());
        Money money2 = new Money(new BigDecimal("10.127"), euro);
        assertEquals(new BigDecimal("10.13"), money2.getAmount());
    }

    @Test
    @DisplayName("negative amount is rejected")
    void negative_amount_is_rejected() {
        assertThrows(InvalidOperationException.class, () -> new Money(new BigDecimal("-100"), euro));
    }

    @Test
    @DisplayName("adding money of the same currency sums the amounts")
    void adding_money_of_the_same_currency_sums_the_amounts() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.127"), euro);

        assertEquals(new BigDecimal("20.25"), money.add(money2).getAmount());
        assertEquals(euro, money.getCurrency());
    }

    @Test
    @DisplayName("subtracting money of the same currency yields the difference")
    void subtracting_money_of_the_same_currency_yields_the_difference() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.127"), euro);

        assertEquals(new BigDecimal("0.01"), money2.subtract(money).getAmount());
        assertEquals(euro, money.getCurrency());
    }

    @Test
    @DisplayName("subtracting below zero is rejected")
    void subtracting_below_zero_is_rejected() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.127"), euro);

        assertThrows(InvalidOperationException.class, () -> money.subtract(money2));
    }

    @Test
    @DisplayName("arithmetic across different currencies is rejected")
    void arithmetic_across_different_currencies_is_rejected() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.127"), usd);
        assertThrows(CurrencyMismatchException.class, () -> money.add(money2));
        assertThrows(CurrencyMismatchException.class, () -> money.subtract(money2));
    }

    @Test
    @DisplayName("comparing money across different currencies is rejected")
    void comparing_money_across_different_currencies_is_rejected() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.127"), usd);
        assertThrows(CurrencyMismatchException.class, () -> money.compareTo(money2));
    }

    @Test
    @DisplayName("compareTo orders money by amount within one currency")
    void compareTo_orders_money_by_amount_within_one_currency() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.127"), euro);
        Integer comparisonResult = money.compareTo(money2);
        assertEquals(-1, comparisonResult);
    }

    @Test
    @DisplayName("isZero reflects whether the amount is zero")
    void isZero_reflects_whether_the_amount_is_zero() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("0.001"), euro);
        assertFalse(money.isZero());
        assertTrue(money2.isZero());
    }

    @Test
    @DisplayName("money with equal amount and currency are equal regardless of input scale")
    void money_with_equal_amount_and_currency_are_equal_regardless_of_input_scale() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.12400"), euro);
        assertEquals(0, money.compareTo(money2));
        assertEquals(money, money2);
        assertEquals(money.hashCode(), money2.hashCode());
    }

    @Test
    @DisplayName("money with same amount but different currency are not equal")
    void money_with_same_amount_but_different_currency_are_not_equal() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        Money money2 = new Money(new BigDecimal("10.125"), usd);
        assertNotEquals(money, money2);
    }

    @Test
    @DisplayName("toString shows currency code and amount")
    void toString_shows_currency_code_and_amount() {
        Money money = new Money(new BigDecimal("10.125"), euro);
        assertTrue(money.toString().contains(euro.getCurrencyCode()));
        assertTrue(money.toString().contains("10.12"));
    }
}
