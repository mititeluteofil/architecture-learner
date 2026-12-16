package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Annuity repayment schedule")
class RepaymentScheduleTest {

    static final Currency EUR = Currency.getInstance("EUR");

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static RepaymentSchedule schedule(String principal, String percent, int months, LocalDate firstDue) {
        return RepaymentSchedule.annuity(eur(principal), new InterestRate(new BigDecimal(percent)), new Term(months),
            firstDue);
    }

    static Money paymentOf(Installment i) {
        return i.principalDue().plus(i.interestDue());
    }

    @Test
    @DisplayName("10,000 EUR at 6% over 12 months pays 860.66 a month")
    void known_annuity() {
        RepaymentSchedule schedule = schedule("10000", "6", 12, LocalDate.of(2025, 2, 1));
        assertThat(schedule.installments()).hasSize(12);
        assertThat(paymentOf(schedule.installments().get(0))).isEqualTo(eur("860.66"));
        assertThat(paymentOf(schedule.installments().get(10))).isEqualTo(eur("860.66"));
        assertThat(schedule.installments().get(0).interestDue()).isEqualTo(eur("50"));
        assertThat(schedule.outstandingPrincipal()).isEqualTo(eur("10000"));
    }

    @Test
    @DisplayName("the last installment absorbs the rounding remainder and principal sums exactly")
    void last_absorbs_remainder() {
        RepaymentSchedule schedule = schedule("10000", "6", 12, LocalDate.of(2025, 2, 1));
        Money total = Money.zero(EUR);
        for (Installment i : schedule.installments()) {
            total = total.plus(i.principalDue());
        }
        assertThat(total).isEqualTo(eur("10000"));
        Installment last = schedule.installments().get(11);
        assertThat(paymentOf(last).amount()).isBetween(new BigDecimal("860.00"), new BigDecimal("861.50"));
    }

    @Test
    @DisplayName("a zero rate splits the principal evenly with no interest")
    void zero_rate() {
        RepaymentSchedule schedule = schedule("1200", "0", 12, LocalDate.of(2025, 2, 1));
        assertThat(schedule.installments()).allSatisfy(i -> {
            assertThat(i.principalDue()).isEqualTo(eur("100"));
            assertThat(i.interestDue()).isEqualTo(Money.zero(EUR));
        });
    }

    @Test
    @DisplayName("principal is capped at the remaining balance when the payment rounds up past it")
    void capped_at_balance() {
        RepaymentSchedule schedule = schedule("1.81", "0", 360, LocalDate.of(2025, 2, 1));
        Money total = Money.zero(EUR);
        for (Installment i : schedule.installments()) {
            assertThat(i.principalDue().amount().signum()).isGreaterThanOrEqualTo(0);
            total = total.plus(i.principalDue());
        }
        assertThat(total).isEqualTo(eur("1.81"));
    }

    @Test
    @DisplayName("due dates are first due plus i-1 months, so 31 January does not drift to the 28th")
    void due_dates_do_not_drift() {
        RepaymentSchedule schedule = schedule("1200", "0", 4, LocalDate.of(2025, 1, 31));
        assertThat(schedule.installments()).extracting(Installment::dueDate).containsExactly(
            LocalDate.of(2025, 1, 31), LocalDate.of(2025, 2, 28), LocalDate.of(2025, 3, 31),
            LocalDate.of(2025, 4, 30));
    }

    @Test
    @DisplayName("oldest unsettled is the first installment until it is paid")
    void oldest_unsettled() {
        RepaymentSchedule schedule = schedule("1200", "0", 12, LocalDate.of(2025, 2, 1));
        assertThat(schedule.oldestUnsettled()).map(Installment::number).contains(1);
    }

    @Test
    @DisplayName("interest rate and term reject out-of-range values")
    void value_validation() {
        assertThatThrownBy(() -> new InterestRate(new BigDecimal("-0.01"))).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new InterestRate(new BigDecimal("100.01"))).isInstanceOf(IllegalArgumentException.class);
        assertThat(new InterestRate(new BigDecimal("100")).annualPercent()).isEqualByComparingTo("100");
        assertThatThrownBy(() -> new Term(0)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new Term(361)).isInstanceOf(IllegalArgumentException.class);
        assertThat(new Term(360).months()).isEqualTo(360);
    }
}
