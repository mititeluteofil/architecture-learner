package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class LoanTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);
    static final InterestRate RATE = InterestRate.ofPercent("12");
    static final Term TERM = new Term(3);
    static final DelinquencyPolicy POLICY = DelinquencyPolicy.standard();

    static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    /** 1000.00 at 12% over 3 months, first due on D1: installments of 340.02 / 340.02 / 340.03. */
    static Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("1000.00"), RATE, TERM, D1);
    }

    static Loan active() {
        Loan loan = draft();
        loan.activate(D1);
        return loan;
    }

    static Money totalDue(Loan loan) {
        return loan.schedule().totalOutstanding();
    }

    static PaymentApplication pay(Loan loan, Money amount, LocalDate on) {
        return loan.applyPayment(PaymentId.newId(), amount, on);
    }

    @Test
    void originateHoldsMandatoryFieldsAndSchedule() {
        LoanId id = LoanId.newId();
        BorrowerId b = new BorrowerId(UUID.randomUUID());
        Loan loan = Loan.originate(id, b, eur("1000"), RATE, TERM, D1);
        assertThat(loan.id()).isEqualTo(id);
        assertThat(loan.borrower()).isEqualTo(b);
        assertThat(loan.principal()).isEqualTo(eur("1000.00"));
        assertThat(loan.outstanding()).isEqualTo(eur("1000.00"));
        assertThat(loan.rate()).isEqualTo(RATE);
        assertThat(loan.term()).isEqualTo(TERM);
        assertThat(loan.schedule().installments()).hasSize(3);
        assertThat(loan.state()).isEqualTo(new Draft());
    }

    @Test
    void originateRejectsMissingFieldsAndZeroPrincipal() {
        BorrowerId b = new BorrowerId(UUID.randomUUID());
        LoanId id = LoanId.newId();
        assertThatThrownBy(() -> Loan.originate(null, b, eur("1"), RATE, TERM, D1)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.originate(id, null, eur("1"), RATE, TERM, D1)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.originate(id, b, null, RATE, TERM, D1)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.originate(id, b, eur("1"), null, TERM, D1)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.originate(id, b, eur("1"), RATE, null, D1)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.originate(id, b, eur("1"), RATE, TERM, null)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.originate(id, b, Money.zero(EUR), RATE, TERM, D1)).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void commandsMutateTheSameInstance() {
        Loan loan = draft();
        loan.activate(D1);
        assertThat(loan.state()).isEqualTo(new Active(D1));
    }

    @Test
    void equalityIsById() {
        Loan loan = draft();
        Loan same = Loan.restore(loan.id(), loan.borrower(), loan.principal(), loan.rate(), loan.term(),
                loan.schedule(), new Active(D1), 5);
        assertThat(same).isEqualTo(loan).hasSameHashCodeAs(loan);
        assertThat(draft()).isNotEqualTo(loan);
    }

    @Test
    void partPaymentKeepsActiveAndPaysInterestFirst() {
        Loan loan = active();
        PaymentApplication result = pay(loan, eur("100.00"), D2);
        assertThat(loan.state()).isEqualTo(new Active(D1));
        assertThat(result.applied()).isEqualTo(eur("100.00"));
        assertThat(result.excess()).isEqualTo(eur("0.00"));
        assertThat(result.lines()).containsExactly(new InstallmentAllocation(1, eur("10.00"), eur("90.00")));
        assertThat(loan.outstanding()).isEqualTo(eur("910.00"));
    }

    @Test
    void smallPaymentGoesToInterestOnly() {
        Loan loan = active();
        PaymentApplication result = pay(loan, eur("4.00"), D2);
        assertThat(result.lines()).containsExactly(new InstallmentAllocation(1, eur("4.00"), eur("0.00")));
        assertThat(loan.outstanding()).isEqualTo(eur("1000.00"));
    }

    @Test
    void paymentSpansInstallmentsOldestFirst() {
        Loan loan = active();
        PaymentApplication result = pay(loan, eur("400.00"), D2);
        assertThat(result.lines()).containsExactly(
                new InstallmentAllocation(1, eur("10.00"), eur("330.02")),
                new InstallmentAllocation(2, eur("6.70"), eur("53.28")));
        assertThat(loan.schedule().installments().get(0).isSettled()).isTrue();
        assertThat(loan.schedule().oldestUnsettled().orElseThrow().number()).isEqualTo(2);
    }

    @Test
    void fullPaymentMovesToPaidInFull() {
        Loan loan = active();
        PaymentApplication result = pay(loan, totalDue(loan), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
        assertThat(loan.outstanding().isZero()).isTrue();
        assertThat(result.excess().isZero()).isTrue();
    }

    @Test
    void overpaymentReturnsExcess() {
        Loan loan = active();
        Money due = totalDue(loan);
        PaymentApplication result = pay(loan, due.plus(eur("25.50")), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
        assertThat(result.applied()).isEqualTo(due);
        assertThat(result.excess()).isEqualTo(eur("25.50"));
    }

    @Test
    void paymentsAccumulate() {
        Loan loan = active();
        Money due = totalDue(loan);
        Money first = eur("500.00");
        pay(loan, first, D1);
        pay(loan, due.minus(first), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
    }

    @Test
    void zeroPaymentIsInvalidAmountAndChangesNothing() {
        Loan loan = active();
        long version = loan.version();
        assertThatThrownBy(() -> pay(loan, Money.zero(EUR), D2)).isInstanceOf(InvalidAmount.class);
        assertThat(loan.version()).isEqualTo(version);
        assertThat(loan.outstanding()).isEqualTo(eur("1000.00"));
    }

    @Test
    void paymentInOtherCurrencyIsCurrencyMismatchAndChangesNothing() {
        Loan loan = active();
        loan.pullEvents();
        Money usd = new Money(BigDecimal.ONE, Currency.getInstance("USD"));
        assertThatThrownBy(() -> pay(loan, usd, D2)).isInstanceOf(CurrencyMismatch.class);
        assertThat(loan.pullEvents()).isEmpty();
        assertThat(loan.outstanding()).isEqualTo(eur("1000.00"));
    }

    @Test
    void paymentOnDraftPaidOrClosedLoanIsIllegal() {
        assertThatThrownBy(() -> pay(draft(), eur("1"), D1)).isInstanceOf(IllegalTransition.class);
        Loan paid = active();
        pay(paid, totalDue(paid), D1);
        assertThatThrownBy(() -> pay(paid, eur("1"), D2)).isInstanceOf(IllegalTransition.class);
        paid.close(D2);
        assertThatThrownBy(() -> pay(paid, eur("1"), D2)).isInstanceOf(IllegalTransition.class);
    }

    @Test
    void partPaymentOnDelinquentStaysDelinquentUntilEvaluated() {
        Loan loan = active();
        loan.evaluateDelinquency(D1.plusDays(30), POLICY);
        assertThat(loan.state()).isInstanceOf(Delinquent.class);
        pay(loan, eur("10"), D2);
        assertThat(loan.state()).isInstanceOf(Delinquent.class);
        pay(loan, eur("330.02"), D2);
        assertThat(loan.state()).isInstanceOf(Delinquent.class);
        loan.evaluateDelinquency(D2, POLICY);
        assertThat(loan.state()).isEqualTo(new Active(D2));
    }

    @Test
    void fullPaymentOnDelinquentMovesToPaidInFull() {
        Loan loan = active();
        loan.evaluateDelinquency(D1.plusDays(30), POLICY);
        pay(loan, totalDue(loan), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
    }

    @Test
    void thirtyDaysPastDueIsDelinquentTwentyNineIsNot() {
        Loan loan = active();
        loan.evaluateDelinquency(D1.plusDays(29), POLICY);
        assertThat(loan.state()).isEqualTo(new Active(D1));
        loan.evaluateDelinquency(D1.plusDays(30), POLICY);
        assertThat(loan.state()).isEqualTo(new Delinquent(D1.plusDays(30), 30));
    }

    @Test
    void nothingIsOverdueOnTheFirstDueDate() {
        Loan loan = active();
        loan.evaluateDelinquency(D1, POLICY);
        assertThat(loan.state()).isEqualTo(new Active(D1));
    }

    @Test
    void delinquentDaysGrowWithoutNewEventAndKeepSince() {
        Loan loan = active();
        loan.evaluateDelinquency(D1.plusDays(30), POLICY);
        loan.pullEvents();
        loan.evaluateDelinquency(D1.plusDays(35), POLICY);
        assertThat(loan.state()).isEqualTo(new Delinquent(D1.plusDays(30), 35));
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    void evaluationDoesNothingOnDraftPaidAndClosed() {
        Loan draft = draft();
        draft.evaluateDelinquency(D1.plusDays(90), POLICY);
        assertThat(draft.state()).isEqualTo(new Draft());

        Loan paid = active();
        pay(paid, totalDue(paid), D1);
        paid.evaluateDelinquency(D1.plusDays(90), POLICY);
        assertThat(paid.state()).isEqualTo(new PaidInFull(D1));

        paid.close(D2);
        paid.evaluateDelinquency(D2.plusDays(90), POLICY);
        assertThat(paid.state()).isEqualTo(new Closed(D2));
    }

    @Test
    void delinquentCannotCloseDirectly() {
        Loan delinquent = active();
        delinquent.evaluateDelinquency(D1.plusDays(30), POLICY);
        assertThatThrownBy(() -> delinquent.close(D2)).isInstanceOf(IllegalTransition.class);
    }

    @Test
    void closeFromPaidInFull() {
        Loan loan = active();
        pay(loan, totalDue(loan), D1);
        loan.close(D2);
        assertThat(loan.state()).isEqualTo(new Closed(D2));
        assertThatThrownBy(() -> loan.activate(D2)).isInstanceOf(IllegalTransition.class);
    }

    @Test
    void illegalTransitionCarriesFromAndTo() {
        assertThatThrownBy(() -> draft().close(D1))
                .isInstanceOfSatisfying(IllegalTransition.class, e -> {
                    assertThat(e.from()).isEqualTo("DRAFT");
                    assertThat(e.to()).isEqualTo("CLOSED");
                });
    }

    @Test
    void datesBeforeTheStateDateAreRejected() {
        Loan active = draft();
        active.activate(D2);
        assertThatThrownBy(() -> active.evaluateDelinquency(D1, POLICY)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> pay(active, eur("1"), D1)).isInstanceOf(IllegalArgumentException.class);
        Loan paid = active();
        pay(paid, totalDue(paid), D2);
        assertThatThrownBy(() -> paid.close(D1)).isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    void restoreRecordsNoEventsAndKeepsVersion() {
        Loan loan = active();
        Loan copy = Loan.restore(loan.id(), loan.borrower(), loan.principal(), loan.rate(), loan.term(),
                loan.schedule(), loan.state(), loan.version());
        assertThat(copy.pullEvents()).isEmpty();
        assertThat(copy.version()).isEqualTo(loan.version());
        assertThat(copy.schedule()).isEqualTo(loan.schedule());
    }
}
