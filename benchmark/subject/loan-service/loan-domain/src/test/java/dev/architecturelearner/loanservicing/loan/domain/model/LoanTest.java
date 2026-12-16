package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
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
    /** Well past the first due date (D2) plus the 30-day threshold. */
    static final LocalDate LATE = LocalDate.of(2025, 3, 20);
    static final InterestRate NO_INTEREST = new InterestRate(BigDecimal.ZERO);
    static final Term FOUR_MONTHS = new Term(4);

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static PaymentId pid() {
        return new PaymentId(UUID.randomUUID());
    }

    /** 100.00 EUR at 0% over 4 months, first due D2: four installments of 25.00. */
    static Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100.00"),
                NO_INTEREST, FOUR_MONTHS, D2);
    }

    static Loan active() {
        Loan loan = draft();
        loan.activate(D1);
        return loan;
    }

    static Loan delinquent() {
        Loan loan = active();
        loan.evaluateDelinquency(LATE, DelinquencyPolicy.standard());
        return loan;
    }

    static Loan paidInFull() {
        Loan loan = active();
        loan.applyPayment(pid(), eur("100.00"), D2);
        return loan;
    }

    static Loan closed() {
        Loan loan = paidInFull();
        loan.close(D2);
        return loan;
    }

    @Nested
    @DisplayName("construction")
    class Construction {
        LoanId id = LoanId.newId();
        BorrowerId borrower = new BorrowerId(UUID.randomUUID());

        @Test
        @DisplayName("loan cannot be created with a missing mandatory field")
        void loan_cannot_be_created_with_a_missing_mandatory_field() {
            assertThatThrownBy(() -> Loan.originate(null, borrower, eur("10"), NO_INTEREST, FOUR_MONTHS, D2))
                    .isInstanceOf(NullPointerException.class).hasMessageContaining("id");
            assertThatThrownBy(() -> Loan.originate(id, null, eur("10"), NO_INTEREST, FOUR_MONTHS, D2))
                    .isInstanceOf(NullPointerException.class).hasMessageContaining("borrower");
            assertThatThrownBy(() -> Loan.originate(id, borrower, null, NO_INTEREST, FOUR_MONTHS, D2))
                    .isInstanceOf(NullPointerException.class).hasMessageContaining("principal");
        }

        @Test
        @DisplayName("loan cannot be created with a non-positive principal")
        void loan_cannot_be_created_with_a_non_positive_principal() {
            assertThatThrownBy(() -> Loan.originate(id, borrower, eur("0"), NO_INTEREST, FOUR_MONTHS, D2)).isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> Loan.originate(id, borrower, eur("-1"), NO_INTEREST, FOUR_MONTHS, D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("a draft starts with outstanding = principal")
        void a_draft_starts_with_outstanding_equal_to_principal() {
            Loan loan = Loan.originate(id, borrower, eur("10"), NO_INTEREST, FOUR_MONTHS, D2);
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
            Loan a = Loan.originate(id, borrower, eur("10"), NO_INTEREST, FOUR_MONTHS, D2);
            Loan b = Loan.originate(id, new BorrowerId(UUID.randomUUID()), eur("99"), NO_INTEREST, FOUR_MONTHS, D2);
            b.activate(D1);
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
            Loan loan = draft();
            loan.activate(D1);
            assertThat(loan.state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("activation changes the loan in place")
        void activation_changes_the_loan_in_place() {
            Loan loan = draft();
            loan.activate(D1);
            assertThat(loan.state()).isEqualTo(new Active(D1));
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
            Loan paid = active();
            paid.applyPayment(pid(), eur("30.50"), D2);
            assertThat(paid.outstanding()).isEqualTo(eur("69.50"));
            assertThat(paid.principal()).isEqualTo(eur("100"));
            assertThat(paid.state()).isEqualTo(new Active(D1));
        }

        @Test
        @DisplayName("payment changes the loan in place")
        void payment_changes_the_loan_in_place() {
            Loan loan = active();
            loan.applyPayment(pid(), eur("30"), D2);
            assertThat(loan.outstanding()).isEqualTo(eur("70"));
        }

        @Test
        @DisplayName("payment that clears the balance marks the loan paid in full")
        void payment_that_clears_the_balance_marks_the_loan_paid_in_full() {
            Loan paid = paidInFull();
            assertThat(paid.state()).isEqualTo(new PaidInFull(D2));
            assertThat(paid.outstanding().isZero()).isTrue();
        }

        @Test
        @DisplayName("payment larger than the outstanding balance returns the surplus as excess")
        void payment_larger_than_the_outstanding_balance_returns_the_surplus_as_excess() {
            Loan loan = active();
            PaymentApplication result = loan.applyPayment(pid(), eur("100.01"), D2);
            assertThat(result.excess()).isEqualTo(eur("0.01"));
            assertThat(result.applied()).isEqualTo(eur("100.00"));
            assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
        }

        @Test
        @DisplayName("zero or negative payment is rejected")
        void zero_or_negative_payment_is_rejected() {
            assertThatThrownBy(() -> active().applyPayment(pid(), eur("0"), D2)).isInstanceOf(InvalidAmount.class);
            assertThatThrownBy(() -> active().applyPayment(pid(), eur("-5"), D2)).isInstanceOf(InvalidAmount.class);
        }

        @Test
        @DisplayName("payment in a different currency is rejected")
        void payment_in_a_different_currency_is_rejected() {
            Money usd = new Money(new BigDecimal("10"), USD);
            assertThatThrownBy(() -> active().applyPayment(pid(), usd, D2)).isInstanceOf(CurrencyMismatch.class);
        }

        @Test
        @DisplayName("payment is rejected when loan is draft, paid in full or closed")
        void payment_is_rejected_when_loan_is_draft_paid_in_full_or_closed() {
            for (Loan loan : List.of(draft(), paidInFull(), closed())) {
                assertThatThrownBy(() -> loan.applyPayment(pid(), eur("1"), D2)).isInstanceOf(IllegalTransition.class);
            }
        }

        @Test
        @DisplayName("payment on a delinquent loan is accepted and keeps it delinquent until cleared")
        void payment_on_a_delinquent_loan_is_accepted() {
            Loan partial = delinquent();
            LoanState before = partial.state();
            partial.applyPayment(pid(), eur("40"), LATE);
            assertThat(partial.outstanding()).isEqualTo(eur("60"));
            assertThat(partial.state()).isEqualTo(before);

            Loan cleared = delinquent();
            cleared.applyPayment(pid(), eur("100"), LATE);
            assertThat(cleared.state()).isEqualTo(new PaidInFull(LATE));
        }

        @Test
        @DisplayName("payment is rejected when dated before the current state's date")
        void payment_is_rejected_when_dated_before_the_state_date() {
            assertThatThrownBy(() -> active().applyPayment(pid(), eur("1"), D1.minusDays(1)))
                    .isInstanceOf(IllegalArgumentException.class);
        }
    }

    @Nested
    @DisplayName("evaluateDelinquency")
    class EvaluateDelinquency {

        @Test
        @DisplayName("active loan becomes delinquent and balance is unchanged")
        void active_loan_becomes_delinquent() {
            Loan loan = delinquent();
            assertThat(loan.state()).isEqualTo(new Delinquent(LATE, 38));
            assertThat(loan.outstanding()).isEqualTo(eur("100"));
        }

        @Test
        @DisplayName("a draft, paid in full or closed loan is left alone")
        void other_states_are_left_alone() {
            for (Loan loan : List.of(draft(), paidInFull(), closed())) {
                LoanState before = loan.state();
                loan.evaluateDelinquency(LATE, DelinquencyPolicy.standard());
                assertThat(loan.state()).isEqualTo(before);
            }
        }

        @Test
        @DisplayName("evaluating before the active date is rejected")
        void before_active_date_is_rejected() {
            assertThatThrownBy(() -> active().evaluateDelinquency(D1.minusDays(1), DelinquencyPolicy.standard()))
                    .isInstanceOf(IllegalArgumentException.class);
        }

        @Test
        @DisplayName("delinquent loan becomes active again once evaluated under a policy it meets")
        void delinquent_becomes_active() {
            Loan loan = delinquent();
            loan.evaluateDelinquency(LATE, new DelinquencyPolicy(1000));
            assertThat(loan.state()).isEqualTo(new Active(LATE));
        }
    }

    @Nested
    @DisplayName("close")
    class Close {

        @Test
        @DisplayName("paid in full loan can be closed")
        void paid_in_full_loan_can_be_closed() {
            Loan loan = paidInFull();
            loan.close(D2);
            assertThat(loan.state()).isEqualTo(new Closed(D2));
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
