package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

@DisplayName("Loan payment allocation, delinquency and events")
class LoanPaymentAllocationTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate START = LocalDate.of(2025, 1, 1);
    static final LocalDate FIRST_DUE = LocalDate.of(2025, 2, 1);
    static final DelinquencyPolicy POLICY = DelinquencyPolicy.STANDARD;

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static PaymentId payment() {
        return new PaymentId(UUID.randomUUID());
    }

    /** 1,200 EUR at 12% over 12 months: first installment interest is 12.00. */
    static Loan active() {
        Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("1200"),
            new InterestRate(new BigDecimal("12")), new Term(12), FIRST_DUE);
        loan.activate(START);
        return loan;
    }

    @Test
    @DisplayName("interest is paid before principal, oldest installment first")
    void interest_then_principal() {
        Loan loan = active();
        Installment first = loan.schedule().installments().get(0);
        Money interest = first.interestDue();
        assertThat(interest).isEqualTo(eur("12"));

        PaymentApplication partial = loan.applyPayment(payment(), eur("5"), FIRST_DUE);
        assertThat(partial.lines()).singleElement().satisfies(line -> {
            assertThat(line.installmentNumber()).isEqualTo(1);
            assertThat(line.interest()).isEqualTo(eur("5"));
            assertThat(line.principal()).isEqualTo(Money.zero(EUR));
        });
        assertThat(loan.outstandingBalance()).isEqualTo(eur("1200"));

        Money rest = first.interestDue().plus(first.principalDue()).minus(eur("5"));
        PaymentApplication finish = loan.applyPayment(payment(), rest.plus(eur("1")), FIRST_DUE);
        assertThat(finish.lines()).hasSize(2);
        assertThat(finish.lines().get(0).installmentNumber()).isEqualTo(1);
        assertThat(finish.lines().get(0).interest()).isEqualTo(eur("7"));
        assertThat(finish.lines().get(0).principal()).isEqualTo(first.principalDue());
        assertThat(finish.lines().get(1).installmentNumber()).isEqualTo(2);
        assertThat(finish.lines().get(1).interest()).isEqualTo(eur("1"));
        assertThat(loan.schedule().oldestUnsettled()).map(Installment::number).contains(2);
    }

    @Test
    @DisplayName("paying the whole schedule plus extra settles the loan and returns the excess")
    void excess_on_overpayment() {
        Loan loan = active();
        Money total = Money.zero(EUR);
        for (Installment i : loan.schedule().installments()) {
            total = total.plus(i.principalDue()).plus(i.interestDue());
        }
        PaymentApplication result = loan.applyPayment(payment(), total.plus(eur("42.50")), FIRST_DUE);
        assertThat(result.applied()).isEqualTo(total);
        assertThat(result.excess()).isEqualTo(eur("42.50"));
        assertThat(result.lines()).hasSize(12);
        assertThat(loan.state()).isEqualTo(new PaidInFull(FIRST_DUE));
        assertThat(loan.outstandingBalance()).isEqualTo(Money.zero(EUR));
    }

    @Test
    @DisplayName("a loan stays active when only the principal is repaid but interest remains due")
    void not_paid_in_full_while_interest_remains() {
        Loan loan = active();
        Money principalOnly = Money.zero(EUR);
        for (Installment i : loan.schedule().installments()) {
            principalOnly = principalOnly.plus(i.principalDue());
        }
        loan.applyPayment(payment(), principalOnly, FIRST_DUE);
        assertThat(loan.state()).isEqualTo(new Active(START));
    }

    @Test
    @DisplayName("29 days past due is not delinquent; 30 days is")
    void delinquency_threshold() {
        Loan almost = active();
        almost.evaluateDelinquency(FIRST_DUE.plusDays(29), POLICY);
        assertThat(almost.state()).isEqualTo(new Active(START));

        Loan late = active();
        late.evaluateDelinquency(FIRST_DUE.plusDays(30), POLICY);
        assertThat(late.state()).isEqualTo(new Delinquent(FIRST_DUE.plusDays(30), 30));
    }

    @Test
    @DisplayName("a delinquent loan is cured when it drops below the threshold")
    void cure_when_paid_up() {
        Loan loan = active();
        LocalDate late = FIRST_DUE.plusDays(45);
        loan.evaluateDelinquency(late, POLICY);
        assertThat(loan.state()).isInstanceOf(Delinquent.class);

        loan.evaluateDelinquency(late, POLICY);
        assertThat(loan.state()).isInstanceOf(Delinquent.class);

        Installment first = loan.schedule().installments().get(0);
        loan.applyPayment(payment(), first.principalDue().plus(first.interestDue()), late);
        loan.evaluateDelinquency(FIRST_DUE.plusMonths(1).plusDays(10), POLICY);
        assertThat(loan.state()).isEqualTo(new Active(FIRST_DUE.plusMonths(1).plusDays(10)));
    }

    @Test
    @DisplayName("evaluating delinquency does nothing for draft, paid in full or closed loans")
    void evaluate_ignored_in_other_states() {
        LocalDate far = FIRST_DUE.plusYears(5);
        Loan draft = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("10"),
            new InterestRate(BigDecimal.ZERO), new Term(1), FIRST_DUE);
        draft.evaluateDelinquency(far, POLICY);
        assertThat(draft.state()).isEqualTo(new Draft());

        Loan paid = active();
        paid.applyPayment(payment(), eur("5000"), START);
        paid.evaluateDelinquency(far, POLICY);
        assertThat(paid.state()).isEqualTo(new PaidInFull(START));

        paid.close(START);
        paid.evaluateDelinquency(far, POLICY);
        assertThat(paid.state()).isEqualTo(new Closed(START));
    }

    @Test
    @DisplayName("an active loan not yet due is never delinquent")
    void not_due_yet() {
        Loan loan = active();
        loan.evaluateDelinquency(START.plusDays(10), POLICY);
        assertThat(loan.state()).isEqualTo(new Active(START));
    }

    @Test
    @DisplayName("events are recorded in order and pullEvents drains them")
    void events_are_recorded_and_drained() {
        Loan loan = active();
        loan.evaluateDelinquency(FIRST_DUE.plusDays(30), POLICY);
        loan.applyPayment(payment(), eur("5000"), FIRST_DUE.plusDays(31));
        loan.close(FIRST_DUE.plusDays(32));

        List<LoanEvent> events = loan.pullEvents();
        assertThat(events).extracting(Object::getClass).containsExactly(
            LoanOriginated.class, LoanActivated.class, LoanDelinquent.class, PaymentApplied.class,
            LoanPaidInFull.class, LoanClosed.class);
        assertThat(events).allSatisfy(e -> assertThat(e.loanId()).isEqualTo(loan.id()));
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("curing records LoanCured")
    void cure_records_event() {
        Loan loan = active();
        loan.markDelinquent(FIRST_DUE, 30);
        loan.pullEvents();
        loan.cure(FIRST_DUE);
        assertThat(loan.pullEvents()).singleElement().isInstanceOf(LoanCured.class);
    }

    @Test
    @DisplayName("version starts at zero")
    void version_starts_at_zero() {
        assertThat(active().version()).isZero();
    }
}
