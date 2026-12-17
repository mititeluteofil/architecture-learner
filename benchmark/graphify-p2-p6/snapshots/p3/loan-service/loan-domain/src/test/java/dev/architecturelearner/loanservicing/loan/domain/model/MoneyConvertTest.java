package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class MoneyConvertTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final Currency JPY = Currency.getInstance("JPY");

    @Test
    void convertsAndRoundsToTargetMinorUnit() {
        Money usd = new Money(new BigDecimal("10.00"), USD);
        assertThat(usd.convertTo(EUR, new BigDecimal("0.9255"), RoundingMode.HALF_EVEN))
                .isEqualTo(new Money(new BigDecimal("9.26"), EUR)); // 9.255 -> tie -> even
        assertThat(usd.convertTo(EUR, new BigDecimal("0.9255"), RoundingMode.DOWN))
                .isEqualTo(new Money(new BigDecimal("9.25"), EUR));
        Money yen = usd.convertTo(JPY, new BigDecimal("150.5"), RoundingMode.HALF_EVEN);
        assertThat(yen.amount()).isEqualByComparingTo("1505");
        assertThat(yen.amount().scale()).isZero();
    }

    @Test
    void rejectsNonPositiveRate() {
        Money usd = new Money(BigDecimal.ONE, USD);
        assertThatThrownBy(() -> usd.convertTo(EUR, BigDecimal.ZERO, RoundingMode.HALF_EVEN))
                .isInstanceOf(InvalidAmount.class);
    }
}
