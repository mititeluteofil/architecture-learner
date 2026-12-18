package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("InterestRate")
class InterestRateTest {

    @Test
    @DisplayName("accepts the bounds 0 and 100")
    void accepts_the_bounds() {
        assertThat(new InterestRate(BigDecimal.ZERO).annualPercent()).isEqualByComparingTo("0");
        assertThat(new InterestRate(new BigDecimal("100")).annualPercent()).isEqualByComparingTo("100");
    }

    @Test
    @DisplayName("rejects values outside 0..100 and null")
    void rejects_out_of_range() {
        assertThatThrownBy(() -> new InterestRate(new BigDecimal("-0.01"))).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new InterestRate(new BigDecimal("100.01"))).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new InterestRate(null)).isInstanceOf(NullPointerException.class);
    }
}
