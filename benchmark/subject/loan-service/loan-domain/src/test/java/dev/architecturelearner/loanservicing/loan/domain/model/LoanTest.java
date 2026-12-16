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
    static final InterestRate NO_INTEREST = new InterestRate(BigDecimal.ZERO);
    static final Term ONE_MONTH = new Term(1);

    Currency euro = Currency.getInstance("EUR");
    Currency usd = Currency.getInstance("USD");

    Money eur(String amount) {
        return new Money(new BigDecimal(amount), euro);
    }

    PaymentId payment() {
        return new PaymentId(UUID.randomUUID());
    }

    Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("10"), NO_INTEREST, ONE_MONTH, D2);
    }

    Loan active() {
        Loan loan = draft();
        loan.activate(D1);
        return loan;
    }

    Loan delinquent() {
        Loan loan = active();
        loan.markDelinquent(D2, 5);
        return loan;
    }

    Loan paid() {
        Loan loan = active();
        loan.applyPayment(payment(), eur("10"), D2);
        return loan;
    }

    Loan closed() {
        Loan loan = paid();
        loan.close(D2);
        return loan;
    }

    @Nested
    @DisplayName("construction")
    class Construction {

        @Test
        @DisplayName("loan cannot be created with a missing mandatory field")
        void missing_mandatory_field() {
            LoanId id = LoanId.newId();
            BorrowerId borrower = new BorrowerId(UUID.randomUUID());
            assertThatThrownBy(() -> Loan.originate(null, borrower, eur("10"), NO_INTEREST, ONE_MONTH, D2))
                .isInstanceOf(NullPointerException.class).hasMessageContaining("id");
            assertThatThrownBy(() -> Loan.originate(id, null, eur("10"), NO_INTEREST, ONE_MONTH, D2))
                .isInstanceOf(NullPointerException.class).hasMessageContaining("borrower");
            assertThatThrownBy(() -> Loan.originate(id, borrower, null, NO_INTEREST, ONE_MONTH, D2))
                .isInstanceOf(NullPointerException.class).hasMessageContaining("principal");
        }

        @Test
        @DisplayName("loan cannot be created with a zero or negative principal")
        void non_positive_principal() {
            LoanId id = LoanId.newId();
            BorrowerId borrower = new BorrowerId(UUID.randomUUID());
            assertThatThrownBy(() -> Loan.originate(id, borrower, Money.zero(euro), NO_INTEREST, ONE_MONTH, D2))
                .isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> Loan.originate(id, borrower, eur("-1"), NO_INTEREST, ONE_MONTH, D2))
                .isInstanceOf(InvalidAmount.class);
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
            Loan a = Loan.originate(id, borrower, eur("10"), NO_INTEREST, ONE_MONTH, D2);
            Loan b = Loan.originate(id, borrower, eur("10"), NO_INTEREST, ONE_MONTH, D2);
            b.activate(D1);
            assertThat(a).isEqualTo(b).hasSameHashCodeAs(b);
            assertThat(a).isNotEqualTo(draft());
        }
    }

    @Nested
    @DisplayName("activate")
    class Activate {

        @Test
        @DisplayName("draft loan becomes active when activated")
        void draft_becomes_active() {
            assertThat(active().state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("activation changes the loan in place")
        void mutates_in_place() {
            Loan loan = draft();
            loan.activate(D1);
            assertThat(loan.state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("activation is rejected when loan is not in draft")
        void rejected_when_not_draft() {
            for (Loan loan : new Loan[] {active(), delinquent(), paid(), closed()}) {
                assertThatThrownBy(() -> loan.activate(D2)).isInstanceOf(IllegalTransition.class);
            }
        }
    }

    @Nested
    @DisplayName("applyPayment")
    class ApplyPayment {

        Loan twelveMonths() {
            Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("12"), NO_INTEREST,
                new Term(12), D2);
            loan.activate(D1);
            return loan;
        }

        @Test
        @DisplayName("payment reduces the outstanding balance by the payment amount")
        void reduces_balance() {
            Loan loan = twelveMonths();
            PaymentApplication result = loan.applyPayment(payment(), eur("4"), D2);
            assertThat(result.applied()).isEqualTo(eur("4"));
            assertThat(result.excess()).isEqualTo(Money.zero(euro));
            assertThat(loan.outstandingBalance()).isEqualTo(eur("8"));
            assertThat(loan.state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("payment that clears the balance marks the loan paid in full")
        void clears_balance() {
            Loan loan = paid();
            assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
            assertThat(loan.outstandingBalance()).isEqualTo(Money.zero(euro));
        }

        @Test
        @DisplayName("payment larger than the outstanding balance returns the rest as excess (ADR-0026)")
        void overpayment() {
            Loan loan = active();
            PaymentApplication result = loan.applyPayment(payment(), eur("10.01"), D2);
            assertThat(result.applied()).isEqualTo(eur("10"));
            assertThat(result.excess()).isEqualTo(eur("0.01"));
            assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
        }

        @Test
        @DisplayName("zero or negative payment is rejected")
        void non_positive_payment() {
            Loan loan = active();
            assertThatThrownBy(() -> loan.applyPayment(payment(), Money.zero(euro), D2))
                .isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> loan.applyPayment(payment(), eur("-1"), D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("payment in a different currency is rejected")
        void other_currency() {
            Loan loan = active();
            assertThatThrownBy(() -> loan.applyPayment(payment(), new Money(BigDecimal.ONE, usd), D2))
                .isInstanceOf(CurrencyMismatch.class);
        }

        @Test
        @DisplayName("payment is rejected when loan is draft, paid in full or closed")
        void rejected_in_other_states() {
            for (Loan loan : new Loan[] {draft(), paid(), closed()}) {
                assertThatThrownBy(() -> loan.applyPayment(payment(), eur("1"), D2))
                    .isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("payment on a delinquent loan is accepted and keeps it delinquent until cleared")
        void delinquent_payment() {
            Loan partial = delinquent();
            partial.applyPayment(payment(), eur("3"), D2);
            assertThat(partial.outstandingBalance()).isEqualTo(eur("7"));
            assertThat(partial.state()).isEqualTo(new Delinquent(D2, 5));

            Loan full = delinquent();
            full.applyPayment(payment(), eur("10"), D2);
            assertThat(full.state()).isEqualTo(new PaidInFull(D2));
        }
    }

    @Nested
    @DisplayName("markDelinquent and cure")
    class MarkDelinquent {

        @Test
        @DisplayName("active loan becomes delinquent with balance unchanged")
        void active_becomes_delinquent() {
            Loan loan = active();
            loan.markDelinquent(D2, 30);
            assertThat(loan.state()).isEqualTo(new Delinquent(D2, 30));
            assertThat(loan.outstandingBalance()).isEqualTo(eur("10"));
        }

        @Test
        @DisplayName("marking delinquent is rejected when loan is not active")
        void rejected_when_not_active() {
            for (Loan loan : new Loan[] {draft(), delinquent(), paid(), closed()}) {
                assertThatThrownBy(() -> loan.markDelinquent(D2, 5)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("a delinquent loan can be cured back to active")
        void cure() {
            Loan loan = delinquent();
            loan.cure(D2);
            assertThat(loan.state()).isEqualTo(new Active(D2));
            assertThatThrownBy(() -> active().cure(D2)).isInstanceOf(IllegalTransition.class);
        }
    }

    @Nested
    @DisplayName("close")
    class Close {

        @Test
        @DisplayName("paid in full loan can be closed")
        void paid_can_be_closed() {
            assertThat(closed().state()).isEqualTo(new Closed(D2));
        }

        @Test
        @DisplayName("closing is rejected while an outstanding balance remains")
        void rejected_with_balance() {
            assertThatThrownBy(() -> active().close(D2)).isInstanceOf(IllegalTransition.class);
            assertThatThrownBy(() -> delinquent().close(D2)).isInstanceOf(IllegalTransition.class);
        }

        @Test
        @DisplayName("closing an already closed loan is rejected")
        void rejected_when_closed() {
            assertThatThrownBy(() -> closed().close(D2)).isInstanceOf(IllegalTransition.class);
        }
    }
}
