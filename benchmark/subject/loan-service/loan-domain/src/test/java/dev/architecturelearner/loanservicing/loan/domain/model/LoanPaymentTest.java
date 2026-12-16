package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Loan payment allocation (ADR-0026)")
class LoanPaymentTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate DUE = LocalDate.of(2025, 2, 10);

    static Money eur(String a) {
        return new Money(new BigDecimal(a), EUR);
    }

    static PaymentId pid() {
        return new PaymentId(UUID.randomUUID());
    }

    /** 1200.00 at 12% over 12 months: installment 1 has 12.00 interest. */
    static Loan active() {
        Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("1200.00"),
                new InterestRate(new BigDecimal("12")), new Term(12), DUE);
        loan.activate(D1);
        loan.pullEvents();
        return loan;
    }

    static Money totalDue(Installment i) {
        return i.principalDue().plus(i.interestDue());
    }

    @Test
    @DisplayName("interest is paid before principal")
    void interest_before_principal() {
        Loan loan = active();
        PaymentApplication result = loan.applyPayment(pid(), eur("10.00"), DUE);
        assertThat(result.lines()).containsExactly(new InstallmentAllocation(1, eur("10.00"), eur("0.00")));
        Installment first = loan.schedule().installments().get(0);
        assertThat(first.interestPaid()).isEqualTo(eur("10.00"));
        assertThat(first.principalPaid()).isEqualTo(eur("0.00"));
        assertThat(loan.outstanding()).isEqualTo(eur("1200.00"));
    }

    @Test
    @DisplayName("the oldest installment is settled before the next one is touched")
    void oldest_first() {
        Loan loan = active();
        Installment first = loan.schedule().installments().get(0);
        PaymentApplication result = loan.applyPayment(pid(), totalDue(first).plus(eur("0.01")), DUE);
        assertThat(result.lines()).containsExactly(
                new InstallmentAllocation(1, first.interestDue(), first.principalDue()),
                new InstallmentAllocation(2, eur("0.01"), eur("0.00")));
        assertThat(loan.schedule().oldestUnsettled().orElseThrow().number()).isEqualTo(2);
        assertThat(result.excess()).isEqualTo(eur("0.00"));
    }

    @Test
    @DisplayName("an early payment also covers the scheduled interest of future installments")
    void early_payment_pays_scheduled_interest() {
        Loan loan = active();
        Installment first = loan.schedule().installments().get(0);
        Installment second = loan.schedule().installments().get(1);
        Money amount = totalDue(first).plus(second.interestDue());
        loan.applyPayment(pid(), amount, D1);
        assertThat(loan.schedule().installments().get(1).interestPaid()).isEqualTo(second.interestDue());
        assertThat(loan.schedule().installments().get(1).principalPaid()).isEqualTo(eur("0.00"));
    }

    @Test
    @DisplayName("paying more than everything owed returns the surplus as excess and pays the loan in full")
    void excess() {
        Loan loan = active();
        Money owed = Money.zero(EUR);
        for (Installment i : loan.schedule().installments()) {
            owed = owed.plus(totalDue(i));
        }
        PaymentApplication result = loan.applyPayment(pid(), owed.plus(eur("5.00")), DUE);
        assertThat(result.excess()).isEqualTo(eur("5.00"));
        assertThat(result.applied()).isEqualTo(owed);
        assertThat(loan.state()).isEqualTo(new PaidInFull(DUE));
        assertThat(loan.outstanding().isZero()).isTrue();
    }

    @Test
    @DisplayName("a rejected payment changes neither the schedule, the state nor the events")
    void no_change_on_rejection() {
        Loan loan = active();
        RepaymentSchedule before = loan.schedule();
        LoanState state = loan.state();
        Money usd = new Money(new BigDecimal("10"), Currency.getInstance("USD"));

        assertThatThrownBy(() -> loan.applyPayment(pid(), usd, DUE)).isInstanceOf(CurrencyMismatch.class);
        assertThatThrownBy(() -> loan.applyPayment(pid(), eur("0"), DUE)).isInstanceOf(RuntimeException.class);
        assertThatThrownBy(() -> loan.applyPayment(pid(), eur("5"), D1.minusDays(1)))
                .isInstanceOf(IllegalArgumentException.class);

        assertThat(loan.schedule()).isEqualTo(before);
        assertThat(loan.state()).isEqualTo(state);
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("a payment on a draft loan is an illegal transition and records nothing")
    void draft_rejects_payment() {
        Loan draft = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100.00"),
                new InterestRate(BigDecimal.ZERO), new Term(2), DUE);
        draft.pullEvents();
        assertThatThrownBy(() -> draft.applyPayment(pid(), eur("1"), DUE)).isInstanceOf(IllegalTransition.class);
        assertThat(draft.pullEvents()).isEmpty();
    }
}
