package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Loan events (ADR-0011)")
class LoanEventsTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate DUE = LocalDate.of(2025, 2, 10);

    static Money eur(String a) {
        return new Money(new BigDecimal(a), EUR);
    }

    static PaymentId pid() {
        return new PaymentId(UUID.randomUUID());
    }

    static final BorrowerId BORROWER = new BorrowerId(UUID.randomUUID());
    static final InterestRate RATE = new InterestRate(BigDecimal.ZERO);

    Loan originate() {
        return Loan.originate(LoanId.newId(), BORROWER, eur("100.00"), RATE, new Term(4), DUE);
    }

    @Test
    @DisplayName("originate records LoanOriginated")
    void originated() {
        Loan loan = originate();
        assertThat(loan.pullEvents()).containsExactly(
                new LoanOriginated(loan.id(), BORROWER, eur("100.00"), RATE, new Term(4)));
    }

    @Test
    @DisplayName("pullEvents returns the events once and clears them")
    void pull_clears() {
        Loan loan = originate();
        assertThat(loan.pullEvents()).hasSize(1);
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("the returned list is not affected by later commands")
    void pulled_list_is_a_snapshot() {
        Loan loan = originate();
        List<LoanEvent> pulled = loan.pullEvents();
        loan.activate(D1);
        assertThat(pulled).hasSize(1);
        assertThatThrownBy(() -> pulled.add(new LoanActivated(loan.id(), D1)))
                .isInstanceOf(UnsupportedOperationException.class);
    }

    @Test
    @DisplayName("a full lifecycle records its events in order")
    void lifecycle_order() {
        Loan loan = originate();
        loan.activate(D1);
        PaymentId first = pid();
        PaymentId second = pid();
        loan.applyPayment(first, eur("40.00"), DUE);
        LocalDate late = DUE.plusDays(60);
        loan.evaluateDelinquency(late, DelinquencyPolicy.standard());
        PaymentApplication last = loan.applyPayment(second, eur("60.00"), late);
        loan.close(late);

        assertThat(last.excess().isZero()).isTrue();
        assertThat(loan.pullEvents()).extracting(e -> e.getClass().getSimpleName()).containsExactly(
                "LoanOriginated", "LoanActivated", "PaymentApplied", "LoanDelinquent",
                "PaymentApplied", "LoanPaidInFull", "LoanClosed");
    }

    @Test
    @DisplayName("PaymentApplied carries applied and excess; LoanPaidInFull follows it")
    void payment_event() {
        Loan loan = originate();
        loan.activate(D1);
        loan.pullEvents();
        PaymentId id = pid();
        loan.applyPayment(id, eur("100.50"), DUE);
        assertThat(loan.pullEvents()).containsExactly(
                new PaymentApplied(loan.id(), id, eur("100.00"), eur("0.50"), DUE),
                new LoanPaidInFull(loan.id(), DUE));
    }

    @Test
    @DisplayName("curing records LoanCured")
    void cured() {
        Loan loan = originate();
        loan.activate(D1);
        loan.evaluateDelinquency(DUE.plusDays(30), DelinquencyPolicy.standard());
        loan.pullEvents();
        loan.evaluateDelinquency(DUE.plusDays(30), new DelinquencyPolicy(1000));
        assertThat(loan.pullEvents()).containsExactly(new LoanCured(loan.id(), DUE.plusDays(30)));
    }

    @Test
    @DisplayName("a rejected command records no event")
    void rejected_records_nothing() {
        Loan loan = originate();
        loan.pullEvents();
        assertThatThrownBy(() -> loan.close(D1)).isInstanceOf(RuntimeException.class);
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("a new loan has version 0")
    void version() {
        assertThat(originate().version()).isZero();
    }
}
