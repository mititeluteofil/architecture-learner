package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.DynamicTest;
import org.junit.jupiter.api.TestFactory;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Arrays;
import java.util.Currency;
import java.util.List;
import java.util.UUID;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/**
 * Every (from, to) pair of ADR-0003, with states read from the sealed hierarchy.
 * Targets reached by a command (activate, payment, close) throw {@link IllegalTransition} when not allowed;
 * the delinquency evaluation never throws, it simply leaves the state alone.
 */
class LoanTransitionTest {

    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);
    /** 30 days after the first installment fell due. */
    static final LocalDate OVERDUE = D1.plusDays(30);
    static final Currency EUR = Currency.getInstance("EUR");
    static final DelinquencyPolicy POLICY = DelinquencyPolicy.standard();

    private static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    private static Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100"),
                InterestRate.ofPercent("12"), new Term(3), D1);
    }

    private static void payAll(Loan loan, LocalDate on) {
        loan.applyPayment(PaymentId.newId(), loan.schedule().totalOutstanding(), on);
    }

    /** Builds a loan in the given state. */
    private static Loan in(Class<? extends LoanState> type) {
        Loan loan = draft();
        if (type == Draft.class) return loan;
        loan.activate(D1);
        if (type == Active.class) return loan;
        if (type == Delinquent.class) {
            loan.evaluateDelinquency(OVERDUE, POLICY);
            return loan;
        }
        payAll(loan, D1);
        if (type == PaidInFull.class) return loan;
        if (type == Closed.class) {
            loan.close(D1);
            return loan;
        }
        throw new AssertionError(type);
    }

    /** Tries to move the loan to the target state. */
    private static void move(Loan loan, Class<? extends LoanState> to) {
        if (to == Draft.class) throw new IllegalTransition("?", "DRAFT"); // nothing leads back to draft
        if (to == Active.class) {
            if (loan.state() instanceof Delinquent) {
                // cure: settle the overdue installment, then re-evaluate
                Installment first = loan.schedule().installments().get(0);
                loan.applyPayment(PaymentId.newId(), first.principalDue().plus(first.interestDue()), D2);
                loan.evaluateDelinquency(D2, POLICY);
            } else {
                loan.activate(D2);
            }
        } else if (to == Delinquent.class) {
            loan.evaluateDelinquency(OVERDUE, POLICY);
        } else if (to == PaidInFull.class) {
            payAll(loan, D2);
        } else {
            loan.close(D2);
        }
    }

    private static boolean allowed(Class<?> from, Class<?> to) {
        return (from == Draft.class && to == Active.class)
                || (from == Active.class && (to == Delinquent.class || to == PaidInFull.class))
                || (from == Delinquent.class && (to == Active.class || to == PaidInFull.class))
                || (from == PaidInFull.class && to == Closed.class);
    }

    @TestFactory
    Stream<DynamicTest> allTwentyFivePairs() {
        List<Class<?>> states = Arrays.asList(LoanState.class.getPermittedSubclasses());
        assertThat(states).hasSize(5);
        return states.stream().flatMap(from -> states.stream().map(to ->
                DynamicTest.dynamicTest(from.getSimpleName() + " -> " + to.getSimpleName(), () -> {
                    @SuppressWarnings("unchecked") var f = (Class<? extends LoanState>) from;
                    @SuppressWarnings("unchecked") var t = (Class<? extends LoanState>) to;
                    Loan loan = in(f);
                    assertThat(loan.state()).isInstanceOf(f);
                    LoanState before = loan.state();
                    if (allowed(from, to)) {
                        move(loan, t);
                        assertThat(loan.state()).isInstanceOf(t);
                    } else if (to == Delinquent.class) {
                        move(loan, t);
                        assertThat(loan.state()).isEqualTo(before);
                    } else {
                        assertThatThrownBy(() -> move(loan, t)).isInstanceOf(IllegalTransition.class);
                        assertThat(loan.state()).isEqualTo(before);
                    }
                })));
    }
}
