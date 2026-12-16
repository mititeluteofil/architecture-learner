package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

@DisplayName("Loan delinquency evaluation")
class LoanDelinquencyTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate DUE = LocalDate.of(2025, 2, 10);
    static final DelinquencyPolicy POLICY = DelinquencyPolicy.standard();

    static Money eur(String a) {
        return new Money(new BigDecimal(a), EUR);
    }

    /** 100.00 at 0% over 4 months: installments of 25.00 due on the 10th from 2025-02-10. */
    static Loan active() {
        Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100.00"),
                new InterestRate(BigDecimal.ZERO), new Term(4), DUE);
        loan.activate(D1);
        loan.pullEvents();
        return loan;
    }

    @Test
    @DisplayName("29 days past due is not delinquent")
    void twenty_nine_days() {
        Loan loan = active();
        loan.evaluateDelinquency(DUE.plusDays(29), POLICY);
        assertThat(loan.state()).isEqualTo(new Active(D1));
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("30 days past due is delinquent")
    void thirty_days() {
        Loan loan = active();
        loan.evaluateDelinquency(DUE.plusDays(30), POLICY);
        assertThat(loan.state()).isEqualTo(new Delinquent(DUE.plusDays(30), 30));
        assertThat(loan.pullEvents()).containsExactly(new LoanDelinquent(loan.id(), 30, DUE.plusDays(30)));
    }

    @Test
    @DisplayName("a loan that is not yet due is not past due")
    void before_first_due_date() {
        Loan loan = active();
        loan.evaluateDelinquency(DUE.minusDays(1), POLICY);
        assertThat(loan.state()).isEqualTo(new Active(D1));
    }

    @Test
    @DisplayName("paying the overdue installment and re-evaluating cures the loan")
    void cure() {
        Loan loan = active();
        LocalDate today = DUE.plusDays(30);
        loan.evaluateDelinquency(today, POLICY);
        loan.pullEvents();

        loan.applyPayment(new PaymentId(UUID.randomUUID()), eur("25.00"), today);
        assertThat(loan.state()).isInstanceOf(Delinquent.class); // a payment alone does not cure
        loan.pullEvents();

        loan.evaluateDelinquency(today, POLICY);
        assertThat(loan.state()).isEqualTo(new Active(today));
        assertThat(loan.pullEvents()).containsExactly(new LoanCured(loan.id(), today));
    }

    @Test
    @DisplayName("re-evaluating a delinquent loan updates days past due, keeps since and records no event")
    void re_evaluation() {
        Loan loan = active();
        LocalDate first = DUE.plusDays(30);
        loan.evaluateDelinquency(first, POLICY);
        loan.pullEvents();

        loan.evaluateDelinquency(first.plusDays(10), POLICY);
        assertThat(loan.state()).isEqualTo(new Delinquent(first, 40));
        assertThat(loan.pullEvents()).isEmpty();
    }
}
