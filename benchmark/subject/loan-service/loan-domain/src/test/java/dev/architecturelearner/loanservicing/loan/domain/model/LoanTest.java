package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Nested;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Loan aggregate")
class LoanTest {

    static final LocalDate D1 = LocalDate.of(2025, 1, 1);
    static final LocalDate D2 = LocalDate.of(2025, 2, 1);

    Currency euro = Currency.getInstance("EUR");
    Currency usd = Currency.getInstance("USD");

    Money eur(String amount) {
        return new Money(new BigDecimal(amount), euro);
    }

    Loan draft() {
        return Loan.draft(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("10"));
    }

    Loan active() {
        return draft().activate(D1);
    }

    @Nested
    @DisplayName("construction")
    class Construction {

        @Test
        @DisplayName("loan cannot be created with a missing mandatory field")
        void missing_mandatory_field() {
            LoanId id = LoanId.newId();
            BorrowerId borrower = new BorrowerId(UUID.randomUUID());
            assertThatThrownBy(() -> Loan.draft(null, borrower, eur("10")))
                .isInstanceOf(NullPointerException.class).hasMessageContaining("id");
            assertThatThrownBy(() -> Loan.draft(id, null, eur("10")))
                .isInstanceOf(NullPointerException.class).hasMessageContaining("borrower");
            assertThatThrownBy(() -> Loan.draft(id, borrower, null))
                .isInstanceOf(NullPointerException.class).hasMessageContaining("principal");
        }

        @Test
        @DisplayName("loan cannot be created with a zero or negative principal")
        void non_positive_principal() {
            LoanId id = LoanId.newId();
            BorrowerId borrower = new BorrowerId(UUID.randomUUID());
            assertThatThrownBy(() -> Loan.draft(id, borrower, Money.zero(euro))).isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> Loan.draft(id, borrower, eur("-1"))).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("a new loan is a draft with the balance equal to the principal")
        void starts_as_draft() {
            Loan loan = draft();
            assertThat(loan.state()).isEqualTo(new Draft());
            assertThat(loan.outstandingBalance()).isEqualTo(loan.principal());
        }

        @Test
        @DisplayName("loans are equal by id only")
        void equal_by_id() {
            LoanId id = LoanId.newId();
            BorrowerId borrower = new BorrowerId(UUID.randomUUID());
            Loan a = Loan.draft(id, borrower, eur("10"));
            assertThat(a).isEqualTo(a.activate(D1)).hasSameHashCodeAs(a.activate(D1));
            assertThat(a).isNotEqualTo(draft());
        }
    }

    @Nested
    @DisplayName("activate")
    class Activate {

        @Test
        @DisplayName("draft loan becomes active when activated")
        void draft_becomes_active() {
            assertThat(draft().activate(D1).state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("activation returns a new instance and leaves the original unchanged")
        void immutable() {
            Loan original = draft();
            Loan activated = original.activate(D1);
            assertThat(original.state()).isEqualTo(new Draft());
            assertThat(activated).isNotSameAs(original);
        }

        @Test
        @DisplayName("activation is rejected when loan is not in draft")
        void rejected_when_not_draft() {
            Loan active = active();
            Loan delinquent = active.markDelinquent(D2, 5);
            Loan paid = active.applyPayment(eur("10"), D2);
            Loan closed = paid.close(D2);
            for (Loan loan : new Loan[] {active, delinquent, paid, closed}) {
                assertThatThrownBy(() -> loan.activate(D2)).isInstanceOf(IllegalTransition.class);
            }
        }
    }

    @Nested
    @DisplayName("applyPayment")
    class ApplyPayment {

        @Test
        @DisplayName("payment reduces the outstanding balance by the payment amount")
        void reduces_balance() {
            Loan loan = active().applyPayment(eur("4"), D2);
            assertThat(loan.outstandingBalance()).isEqualTo(eur("6"));
            assertThat(loan.state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("payment that clears the balance marks the loan paid in full")
        void clears_balance() {
            Loan loan = active().applyPayment(eur("10"), D2);
            assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
            assertThat(loan.outstandingBalance()).isEqualTo(Money.zero(euro));
        }

        @Test
        @DisplayName("payment larger than the outstanding balance is rejected")
        void overpayment() {
            assertThatThrownBy(() -> active().applyPayment(eur("10.01"), D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("zero or negative payment is rejected")
        void non_positive_payment() {
            Loan loan = active();
            assertThatThrownBy(() -> loan.applyPayment(Money.zero(euro), D2)).isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> loan.applyPayment(eur("-1"), D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("payment in a different currency is rejected")
        void other_currency() {
            Loan loan = active();
            assertThatThrownBy(() -> loan.applyPayment(new Money(BigDecimal.ONE, usd), D2))
                .isInstanceOf(CurrencyMismatch.class);
        }

        @Test
        @DisplayName("payment is rejected when loan is draft, paid in full or closed")
        void rejected_in_other_states() {
            Loan paid = active().applyPayment(eur("10"), D2);
            for (Loan loan : new Loan[] {draft(), paid, paid.close(D2)}) {
                assertThatThrownBy(() -> loan.applyPayment(eur("1"), D2)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("payment on a delinquent loan is accepted and keeps it delinquent until cleared")
        void delinquent_payment() {
            Loan delinquent = active().markDelinquent(D2, 5);
            Loan partial = delinquent.applyPayment(eur("3"), D2);
            assertThat(partial.outstandingBalance()).isEqualTo(eur("7"));
            assertThat(partial.state()).isEqualTo(new Delinquent(D2, 5));
            assertThat(delinquent.applyPayment(eur("10"), D2).state()).isEqualTo(new PaidInFull(D2));
        }
    }

    @Nested
    @DisplayName("markDelinquent and cure")
    class MarkDelinquent {

        @Test
        @DisplayName("active loan becomes delinquent with balance unchanged")
        void active_becomes_delinquent() {
            Loan loan = active().markDelinquent(D2, 30);
            assertThat(loan.state()).isEqualTo(new Delinquent(D2, 30));
            assertThat(loan.outstandingBalance()).isEqualTo(eur("10"));
        }

        @Test
        @DisplayName("marking delinquent is rejected when loan is not active")
        void rejected_when_not_active() {
            Loan delinquent = active().markDelinquent(D2, 5);
            Loan paid = active().applyPayment(eur("10"), D2);
            for (Loan loan : new Loan[] {draft(), delinquent, paid, paid.close(D2)}) {
                assertThatThrownBy(() -> loan.markDelinquent(D2, 5)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("a delinquent loan can be cured back to active")
        void cure() {
            assertThat(active().markDelinquent(D2, 5).cure(D2).state()).isEqualTo(new Active(D2));
            assertThatThrownBy(() -> active().cure(D2)).isInstanceOf(IllegalTransition.class);
        }
    }

    @Nested
    @DisplayName("close")
    class Close {

        @Test
        @DisplayName("paid in full loan can be closed")
        void paid_can_be_closed() {
            assertThat(active().applyPayment(eur("10"), D2).close(D2).state()).isEqualTo(new Closed(D2));
        }

        @Test
        @DisplayName("closing is rejected while an outstanding balance remains")
        void rejected_with_balance() {
            assertThatThrownBy(() -> active().close(D2)).isInstanceOf(IllegalTransition.class);
            assertThatThrownBy(() -> active().markDelinquent(D2, 1).close(D2)).isInstanceOf(IllegalTransition.class);
        }

        @Test
        @DisplayName("closing an already closed loan is rejected")
        void rejected_when_closed() {
            Loan closed = active().applyPayment(eur("10"), D2).close(D2);
            assertThatThrownBy(() -> closed.close(D2)).isInstanceOf(IllegalTransition.class);
        }
    }
}
