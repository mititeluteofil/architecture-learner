package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

class LoanEventsTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);
    static final DelinquencyPolicy POLICY = DelinquencyPolicy.standard();

    static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    static Loan loan() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("1000"),
                InterestRate.ofPercent("12"), new Term(3), D1);
    }

    @Test
    void fullLifecycleRecordsEventsInOrder() {
        Loan loan = loan();
        loan.activate(D1);
        loan.evaluateDelinquency(D1.plusDays(30), POLICY);
        loan.applyPayment(PaymentId.newId(), eur("340.02"), D2);
        loan.evaluateDelinquency(D2, POLICY);
        loan.applyPayment(PaymentId.newId(), loan.schedule().totalOutstanding().plus(eur("1")), D2);
        loan.close(D2);

        assertThat(loan.pullEvents()).satisfiesExactly(
                e -> assertThat(e).isInstanceOf(LoanOriginated.class),
                e -> assertThat(e).isInstanceOf(LoanActivated.class),
                e -> assertThat(e).isEqualTo(new LoanDelinquent(loan.id(), D1.plusDays(30), 30)),
                e -> assertThat(e).isInstanceOf(PaymentApplied.class),
                e -> assertThat(e).isEqualTo(new LoanCured(loan.id(), D2)),
                e -> assertThat(e).isInstanceOf(PaymentApplied.class),
                e -> assertThat(e).isEqualTo(new LoanPaidInFull(loan.id(), D2)),
                e -> assertThat(e).isEqualTo(new LoanClosed(loan.id(), D2)));
    }

    @Test
    void pullEventsDrains() {
        Loan loan = loan();
        assertThat(loan.pullEvents()).hasSize(1);
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    void paymentEventCarriesAppliedAndExcess() {
        Loan loan = loan();
        loan.activate(D1);
        loan.pullEvents();
        PaymentId pid = PaymentId.newId();
        Money due = loan.schedule().totalOutstanding();
        loan.applyPayment(pid, due.plus(eur("5")), D2);
        assertThat(loan.pullEvents().get(0))
                .isEqualTo(new PaymentApplied(loan.id(), pid, due, eur("5.00"), D2));
    }

    @Test
    void everyEventExposesTheLoanId() {
        Loan loan = loan();
        loan.activate(D1);
        assertThat(loan.pullEvents()).allMatch(e -> e.loanId().equals(loan.id()));
    }

    @Test
    void versionCountsStateChanges() {
        Loan loan = loan();
        assertThat(loan.version()).isEqualTo(1);
        loan.activate(D1);
        assertThat(loan.version()).isEqualTo(2);
        loan.evaluateDelinquency(D1, POLICY); // nothing due, nothing changes
        assertThat(loan.version()).isEqualTo(2);
    }
}
