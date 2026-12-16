package dev.architecturelearner.loanservicing.loan.domain.service;

import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;

@DisplayName("ScheduleCalculator")
class ScheduleCalculatorTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency JPY = Currency.getInstance("JPY");
    static final LocalDate FIRST = LocalDate.of(2025, 2, 10);

    static Money money(String a, Currency c) {
        return new Money(new BigDecimal(a), c);
    }

    static InterestRate rate(String percent) {
        return new InterestRate(new BigDecimal(percent));
    }

    static Money principalSum(List<Installment> list, Currency c) {
        Money total = Money.zero(c);
        for (Installment i : list) {
            total = total.plus(i.principalDue());
        }
        return total;
    }

    @Test
    @DisplayName("100000 at 6% over 12 months pays 8606.64 a month")
    void known_annuity_figures() {
        List<Installment> list = ScheduleCalculator.annuity(money("100000.00", EUR), rate("6"), new Term(12), FIRST);
        assertThat(list).hasSize(12);
        assertThat(list.get(0).interestDue()).isEqualTo(money("500.00", EUR));
        assertThat(list.get(0).principalDue()).isEqualTo(money("8106.64", EUR));
        for (Installment i : list.subList(0, 11)) {
            assertThat(i.principalDue().plus(i.interestDue())).isEqualTo(money("8606.64", EUR));
        }
        assertThat(principalSum(list, EUR)).isEqualTo(money("100000.00", EUR));
    }

    @Test
    @DisplayName("0% interest splits the principal evenly with no interest and no division by zero")
    void zero_rate() {
        List<Installment> list = ScheduleCalculator.annuity(money("1200.00", EUR), rate("0"), new Term(12), FIRST);
        assertThat(list).allSatisfy(i -> {
            assertThat(i.principalDue()).isEqualTo(money("100.00", EUR));
            assertThat(i.interestDue()).isEqualTo(money("0.00", EUR));
        });
    }

    @Test
    @DisplayName("0% interest puts the rounding remainder on the last installment")
    void zero_rate_remainder() {
        List<Installment> list = ScheduleCalculator.annuity(money("100.00", EUR), rate("0"), new Term(3), FIRST);
        assertThat(list.get(0).principalDue()).isEqualTo(money("33.33", EUR));
        assertThat(list.get(2).principalDue()).isEqualTo(money("33.34", EUR));
    }

    @Test
    @DisplayName("a one-month term is one installment with the whole principal")
    void one_month_term() {
        List<Installment> list = ScheduleCalculator.annuity(money("1000.00", EUR), rate("12"), new Term(1), FIRST);
        assertThat(list).hasSize(1);
        assertThat(list.get(0).principalDue()).isEqualTo(money("1000.00", EUR));
        assertThat(list.get(0).interestDue()).isEqualTo(money("10.00", EUR));
    }

    @Test
    @DisplayName("a zero-decimal currency such as JPY schedules in whole units")
    void jpy() {
        List<Installment> list = ScheduleCalculator.annuity(money("100000", JPY), rate("12"), new Term(3), FIRST);
        assertThat(list.get(0).interestDue()).isEqualTo(money("1000", JPY));
        assertThat(principalSum(list, JPY)).isEqualTo(money("100000", JPY));
        assertThat(list).allSatisfy(i -> assertThat(i.principalDue().amount().scale()).isZero());
    }

    @Test
    @DisplayName("due dates count from the first due date, so month-end does not drift")
    void month_end_dates() {
        List<Installment> list = ScheduleCalculator.annuity(
                money("100.00", EUR), rate("5"), new Term(4), LocalDate.of(2025, 1, 31));
        assertThat(list).extracting(Installment::dueDate).containsExactly(
                LocalDate.of(2025, 1, 31), LocalDate.of(2025, 2, 28),
                LocalDate.of(2025, 3, 31), LocalDate.of(2025, 4, 30));
        assertThat(list).extracting(Installment::number).containsExactly(1, 2, 3, 4);
    }

    @Test
    @DisplayName("a tiny principal over 360 months stays non-negative and sums exactly")
    void tiny_principal_long_term() {
        List<Installment> list = ScheduleCalculator.annuity(money("0.01", EUR), rate("5"), new Term(360), FIRST);
        assertThat(list).hasSize(360);
        assertThat(principalSum(list, EUR)).isEqualTo(money("0.01", EUR));
        assertThat(list).allSatisfy(i -> {
            assertThat(i.principalDue().isNegative()).isFalse();
            assertThat(i.interestDue().isNegative()).isFalse();
        });
    }
}
