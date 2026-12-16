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
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Loan aggregate")
class LoanTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static Loan draft() {
        return Loan.draft(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100.00"));
    }

    static Loan active() {
        return draft().activate(D1);
    }

    static Loan delinquent() {
        return active().markDelinquent(D2, 30);
    }

    static Loan paidInFull() {
        return active().applyPayment(eur("100.00"), D2);
    }

    static Loan closed() {
        return paidInFull().close(D2);
    }

    @Nested
    @DisplayName("construction")
    class Construction {
        LoanId id = LoanId.newId();
        BorrowerId borrower = new BorrowerId(UUID.randomUUID());

        @Test
        @DisplayName("loan cannot be created with a missing mandatory field")
        void loan_cannot_be_created_with_a_missing_mandatory_field() {
            assertThatThrownBy(() -> Loan.draft(null, borrower, eur("10")))
                    .isInstanceOf(NullPointerException.class).hasMessageContaining("id");
            assertThatThrownBy(() -> Loan.draft(id, null, eur("10")))
                    .isInstanceOf(NullPointerException.class).hasMessageContaining("borrower");
            assertThatThrownBy(() -> Loan.draft(id, borrower, null))
                    .isInstanceOf(NullPointerException.class).hasMessageContaining("principal");
        }

        @Test
        @DisplayName("loan cannot be created with a non-positive principal")
        void loan_cannot_be_created_with_a_non_positive_principal() {
            assertThatThrownBy(() -> Loan.draft(id, borrower, eur("0"))).isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> Loan.draft(id, borrower, eur("-1"))).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("a draft starts with outstanding = principal")
        void a_draft_starts_with_outstanding_equal_to_principal() {
            Loan loan = Loan.draft(id, borrower, eur("10"));
            assertThat(loan.outstanding()).isEqualTo(loan.principal());
            assertThat(loan.id()).isEqualTo(id);
            assertThat(loan.borrower()).isEqualTo(borrower);
        }

        @Test
        @DisplayName("a new loan is always a draft")
        void a_new_loan_is_always_a_draft() {
            assertThat(draft().state()).isEqualTo(new Draft());
        }

        @Test
        @DisplayName("loans are equal by id only")
        void loans_are_equal_by_id_only() {
            Loan a = Loan.draft(id, borrower, eur("10"));
            Loan b = Loan.draft(id, new BorrowerId(UUID.randomUUID()), eur("99")).activate(D1);
            assertThat(a).isEqualTo(b).hasSameHashCodeAs(b);
            assertThat(a).isNotEqualTo(draft());
            assertThat(a).isNotEqualTo(null);
        }
    }

    @Nested
    @DisplayName("activate")
    class Activate {

        @Test
        @DisplayName("draft loan becomes active when activated")
        void draft_loan_becomes_active_when_activated() {
            assertThat(draft().activate(D1).state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("activation returns a new instance and leaves the original unchanged")
        void activation_returns_a_new_instance_and_leaves_the_original_unchanged() {
            Loan original = draft();
            Loan activated = original.activate(D1);
            assertThat(activated).isNotSameAs(original);
            assertThat(original.state()).isEqualTo(new Draft());
        }

        @Test
        @DisplayName("activation is rejected when loan is not in draft")
        void activation_is_rejected_when_loan_is_not_in_draft() {
            for (Loan loan : List.of(active(), delinquent(), paidInFull(), closed())) {
                assertThatThrownBy(() -> loan.activate(D2)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("activation with a null date is rejected")
        void activation_with_null_date_is_rejected() {
            assertThatThrownBy(() -> draft().activate(null)).isInstanceOf(NullPointerException.class);
        }
    }

    @Nested
    @DisplayName("applyPayment")
    class ApplyPayment {

        @Test
        @DisplayName("payment reduces the outstanding balance by the payment amount")
        void payment_reduces_the_outstanding_balance_by_the_payment_amount() {
            Loan paid = active().applyPayment(eur("30.50"), D2);
            assertThat(paid.outstanding()).isEqualTo(eur("69.50"));
            assertThat(paid.principal()).isEqualTo(eur("100"));
            assertThat(paid.state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("payment returns a new instance and leaves the original unchanged")
        void payment_leaves_the_original_unchanged() {
            Loan original = active();
            original.applyPayment(eur("30"), D2);
            assertThat(original.outstanding()).isEqualTo(eur("100"));
        }

        @Test
        @DisplayName("payment that clears the balance marks the loan paid in full")
        void payment_that_clears_the_balance_marks_the_loan_paid_in_full() {
            Loan paid = paidInFull();
            assertThat(paid.state()).isEqualTo(new PaidInFull(D2));
            assertThat(paid.outstanding().isZero()).isTrue();
        }

        @Test
        @DisplayName("payment larger than the outstanding balance is rejected")
        void payment_larger_than_the_outstanding_balance_is_rejected() {
            assertThatThrownBy(() -> active().applyPayment(eur("100.01"), D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("zero or negative payment is rejected")
        void zero_or_negative_payment_is_rejected() {
            assertThatThrownBy(() -> active().applyPayment(eur("0"), D2)).isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> active().applyPayment(eur("-5"), D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("payment in a different currency is rejected")
        void payment_in_a_different_currency_is_rejected() {
            Money usd = new Money(new BigDecimal("10"), USD);
            assertThatThrownBy(() -> active().applyPayment(usd, D2)).isInstanceOf(CurrencyMismatch.class);
        }

        @Test
        @DisplayName("payment is rejected when loan is draft, paid in full or closed")
        void payment_is_rejected_when_loan_is_draft_paid_in_full_or_closed() {
            for (Loan loan : List.of(draft(), paidInFull(), closed())) {
                assertThatThrownBy(() -> loan.applyPayment(eur("1"), D2)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("payment on a delinquent loan is accepted and keeps it delinquent until cleared")
        void payment_on_a_delinquent_loan_is_accepted() {
            Loan partial = delinquent().applyPayment(eur("40"), D2);
            assertThat(partial.outstanding()).isEqualTo(eur("60"));
            assertThat(partial.state()).isEqualTo(new Delinquent(D2, 30));

            Loan cleared = delinquent().applyPayment(eur("100"), D2);
            assertThat(cleared.state()).isEqualTo(new PaidInFull(D2));
        }

        @Test
        @DisplayName("payment is rejected when dated before the current state's date")
        void payment_is_rejected_when_dated_before_the_state_date() {
            assertThatThrownBy(() -> active().applyPayment(eur("1"), D1.minusDays(1)))
                    .isInstanceOf(IllegalArgumentException.class);
        }
    }

    @Nested
    @DisplayName("markDelinquent")
    class MarkDelinquent {

        @Test
        @DisplayName("active loan becomes delinquent and balance is unchanged")
        void active_loan_becomes_delinquent() {
            Loan loan = active().markDelinquent(D2, 15);
            assertThat(loan.state()).isEqualTo(new Delinquent(D2, 15));
            assertThat(loan.outstanding()).isEqualTo(eur("100"));
        }

        @Test
        @DisplayName("marking delinquent is rejected when loan is not active")
        void marking_delinquent_is_rejected_when_loan_is_not_active() {
            for (Loan loan : List.of(draft(), delinquent(), paidInFull(), closed())) {
                assertThatThrownBy(() -> loan.markDelinquent(D2, 5)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("days past due must be positive")
        void days_past_due_must_be_positive() {
            assertThatThrownBy(() -> active().markDelinquent(D2, 0)).isInstanceOf(IllegalArgumentException.class);
        }

        @Test
        @DisplayName("marking delinquent before the active date is rejected")
        void before_active_date_is_rejected() {
            assertThatThrownBy(() -> active().markDelinquent(D1.minusDays(1), 5))
                    .isInstanceOf(IllegalArgumentException.class);
        }
    }

    @Nested
    @DisplayName("cure")
    class Cure {

        @Test
        @DisplayName("delinquent loan becomes active again")
        void delinquent_becomes_active() {
            assertThat(delinquent().cure(D2).state()).isEqualTo(new Active(D2));
        }

        @Test
        @DisplayName("cure is rejected unless the loan is delinquent")
        void cure_rejected_unless_delinquent() {
            for (Loan loan : List.of(draft(), active(), paidInFull(), closed())) {
                assertThatThrownBy(() -> loan.cure(D2)).isInstanceOf(IllegalTransition.class);
            }
        }
    }

    @Nested
    @DisplayName("close")
    class Close {

        @Test
        @DisplayName("paid in full loan can be closed")
        void paid_in_full_loan_can_be_closed() {
            assertThat(paidInFull().close(D2).state()).isEqualTo(new Closed(D2));
        }

        @Test
        @DisplayName("closing is rejected while an outstanding balance remains")
        void closing_is_rejected_while_an_outstanding_balance_remains() {
            assertThatThrownBy(() -> active().close(D2)).isInstanceOf(IllegalTransition.class);
            assertThatThrownBy(() -> delinquent().close(D2)).isInstanceOf(IllegalTransition.class);
        }

        @Test
        @DisplayName("closing a draft or an already closed loan is rejected")
        void closing_draft_or_closed_is_rejected() {
            assertThatThrownBy(() -> draft().close(D2)).isInstanceOf(IllegalTransition.class);
            assertThatThrownBy(() -> closed().close(D2)).isInstanceOf(IllegalTransition.class);
        }
    }

    @Test
    @DisplayName("IllegalTransition reports from and to")
    void illegal_transition_reports_from_and_to() {
        assertThatThrownBy(() -> draft().close(D1))
                .isInstanceOfSatisfying(IllegalTransition.class, e -> {
                    assertThat(e.from()).isEqualTo("Draft");
                    assertThat(e.to()).isEqualTo("Closed");
                });
    }
}
