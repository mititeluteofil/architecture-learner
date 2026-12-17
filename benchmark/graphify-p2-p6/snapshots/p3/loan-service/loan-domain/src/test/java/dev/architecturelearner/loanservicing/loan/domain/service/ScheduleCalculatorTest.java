package dev.architecturelearner.loanservicing.loan.domain.service;

import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.RepaymentSchedule;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class ScheduleCalculatorTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency JPY = Currency.getInstance("JPY");
    static final LocalDate FIRST = LocalDate.of(2025, 1, 10);

    static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    static RepaymentSchedule schedule(String principal, String rate, int months, LocalDate first) {
        return RepaymentSchedule.annuity(eur(principal), InterestRate.ofPercent(rate), new Term(months), first);
    }

    @Test
    void thousandAtTwelvePercentOverThreeMonths() {
        List<Installment> list = schedule("1000.00", "12", 3, FIRST).installments();
        assertThat(list).extracting(Installment::principalDue)
                .containsExactly(eur("330.02"), eur("333.32"), eur("336.66"));
        assertThat(list).extracting(Installment::interestDue)
                .containsExactly(eur("10.00"), eur("6.70"), eur("3.37"));
        assertThat(list).extracting(Installment::number).containsExactly(1, 2, 3);
        assertThat(list).allMatch(i -> !i.isSettled());
    }

    @Test
    void zeroRateSplitsPrincipalEvenlyWithRemainderOnLast() {
        List<Installment> list = schedule("100.00", "0", 3, FIRST).installments();
        assertThat(list).extracting(Installment::principalDue)
                .containsExactly(eur("33.33"), eur("33.33"), eur("33.34"));
        assertThat(list).allMatch(i -> i.interestDue().isZero());
    }

    @Test
    void interestRoundsHalfEven() {
        // 10.50 at 12% a year: first month interest is exactly 0.105, a tie, which rounds to the even 0.10
        // (HALF_UP would give 0.11).
        List<Installment> list = schedule("10.50", "12", 2, FIRST).installments();
        assertThat(list.get(0).interestDue()).isEqualTo(eur("0.10"));
        // 10.30 at 12%: 0.103 -> 0.10 (not a tie); 10.50 -> 0.10 shows the tie goes to even
        assertThat(schedule("10.30", "12", 2, FIRST).installments().get(0).interestDue()).isEqualTo(eur("0.10"));
        // 10.70 at 12%: exactly 0.107; and 0.5 tie on an odd digit: 11.50 -> 0.115 -> 0.12
        assertThat(schedule("11.50", "12", 2, FIRST).installments().get(0).interestDue()).isEqualTo(eur("0.12"));
    }

    @Test
    void tinyLoanNeverGoesNegativeAndSumsExactly() {
        RepaymentSchedule s = schedule("0.01", "100", 360, FIRST);
        assertThat(s.installments()).hasSize(360);
        assertThat(s.outstandingPrincipal()).isEqualTo(eur("0.01"));
        assertThat(s.installments()).allMatch(i -> i.principalDue().amount().signum() >= 0);
    }

    @Test
    void monthEndDueDatesComeFromTheFirstDueDate() {
        List<Installment> list = schedule("300.00", "5", 4, LocalDate.of(2025, 1, 31)).installments();
        assertThat(list).extracting(Installment::dueDate).containsExactly(
                LocalDate.of(2025, 1, 31), LocalDate.of(2025, 2, 28),
                LocalDate.of(2025, 3, 31), LocalDate.of(2025, 4, 30));
    }

    @Test
    void leapYearFebruary() {
        List<Installment> list = schedule("300.00", "5", 2, LocalDate.of(2024, 1, 31)).installments();
        assertThat(list.get(1).dueDate()).isEqualTo(LocalDate.of(2024, 2, 29));
    }

    @Test
    void zeroDecimalCurrency() {
        Money principal = new Money(new BigDecimal("1000"), JPY);
        RepaymentSchedule s = RepaymentSchedule.annuity(principal, InterestRate.ofPercent("6"), new Term(12), FIRST);
        assertThat(s.outstandingPrincipal()).isEqualTo(principal);
        assertThat(s.installments().get(0).principalDue().amount().scale()).isZero();
    }

    @Test
    void rejectsNonPositivePrincipal() {
        assertThatThrownBy(() -> RepaymentSchedule.annuity(Money.zero(EUR), InterestRate.ofPercent("5"),
                new Term(3), FIRST)).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void rateAndTermBounds() {
        assertThatThrownBy(() -> InterestRate.ofPercent("-0.01")).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> InterestRate.ofPercent("100.01")).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new Term(0)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new Term(361)).isInstanceOf(IllegalArgumentException.class);
        assertThat(new Term(360).months()).isEqualTo(360);
        assertThat(InterestRate.ofPercent("100").annualPercent()).isEqualByComparingTo("100");
    }

    @Test
    void delinquencyThresholdIsInclusive() {
        DelinquencyPolicy policy = DelinquencyPolicy.standard();
        assertThat(policy.thresholdDays()).isEqualTo(30);
        assertThat(policy.isDelinquent(29)).isFalse();
        assertThat(policy.isDelinquent(30)).isTrue();
        assertThatThrownBy(() -> new DelinquencyPolicy(0)).isInstanceOf(IllegalArgumentException.class);
    }
}
