package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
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

/** Every (from, to) pair of ADR-0003, with states read from the sealed hierarchy. */
class LoanTransitionTest {

    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);
    static final Currency EUR = Currency.getInstance("EUR");

    private static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    private static Loan draft() {
        return Loan.draft(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100"));
    }

    /** Builds a loan in the given state. */
    private static Loan in(Class<? extends LoanState> type) {
        if (type == Draft.class) return draft();
        Loan active = draft().activate(D1);
        if (type == Active.class) return active;
        if (type == Delinquent.class) return active.markDelinquent(D1, 2);
        Loan paid = active.applyPayment(eur("100"), D1);
        if (type == PaidInFull.class) return paid;
        if (type == Closed.class) return paid.close(D1);
        throw new AssertionError(type);
    }

    private static Loan move(Loan loan, Class<? extends LoanState> to) {
        if (to == Draft.class) throw new IllegalTransition("?", "DRAFT"); // nothing leads back to draft
        if (to == Active.class) {
            return loan.state() instanceof Draft ? loan.activate(D2) : loan.cure(D2);
        }
        if (to == Delinquent.class) return loan.markDelinquent(D2, 3);
        if (to == PaidInFull.class) return loan.applyPayment(loan.outstanding(), D2);
        return loan.close(D2);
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
                    if (allowed(from, to)) {
                        assertThat(move(loan, t).state()).isInstanceOf(t);
                    } else {
                        assertThatThrownBy(() -> move(loan, t)).isInstanceOf(IllegalTransition.class);
                    }
                })));
    }
}
