package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.MethodSource;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.UUID;
import java.util.function.Consumer;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * Table-driven check of the ADR-0003 transitions (plus cure from ADR-0006): all 5 x 5 (from, to)
 * rows. Each row runs every command on a loan in {@code from} and asserts that {@code to} is
 * reached only when the row is allowed. A same-state row is never a transition. {@code applyPayment}
 * pays well over the total due (the surplus becomes excess), since a partial payment keeps the state.
 * Delinquency is driven by {@code evaluateDelinquency}: a strict policy marks, a lenient one cures.
 */
class LoanTransitionTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);

    enum S { DRAFT, ACTIVE, DELINQUENT, PAID_IN_FULL, CLOSED }

    record Row(S from, S to, boolean allowed) {
        @Override
        public String toString() {
            return from + " -> " + to + (allowed ? " (allowed)" : " (refused)");
        }
    }

    static final LocalDate FAR = LocalDate.of(2030, 1, 1);
    static final DelinquencyPolicy STRICT = DelinquencyPolicy.standard();
    static final DelinquencyPolicy LENIENT = new DelinquencyPolicy(100_000);

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static Loan loanIn(S s) {
        Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100.00"),
                new InterestRate(new BigDecimal("12")), new Term(12), D1.plusMonths(1));
        switch (s) {
            case DRAFT -> { }
            case ACTIVE -> loan.activate(D1);
            case DELINQUENT -> {
                loan.activate(D1);
                loan.evaluateDelinquency(D1.plusMonths(3), STRICT);
            }
            case PAID_IN_FULL -> {
                loan.activate(D1);
                loan.applyPayment(new PaymentId(UUID.randomUUID()), eur("200.00"), D1);
            }
            case CLOSED -> {
                loan.activate(D1);
                loan.applyPayment(new PaymentId(UUID.randomUUID()), eur("200.00"), D1);
                loan.close(D1);
            }
        }
        return loan;
    }

    static S classify(LoanState state) {
        return switch (state) {
            case Draft d -> S.DRAFT;
            case Active a -> S.ACTIVE;
            case Delinquent d -> S.DELINQUENT;
            case PaidInFull p -> S.PAID_IN_FULL;
            case Closed c -> S.CLOSED;
        };
    }

    static final List<S[]> ALLOWED = List.of(
            new S[] {S.DRAFT, S.ACTIVE},
            new S[] {S.ACTIVE, S.DELINQUENT},
            new S[] {S.ACTIVE, S.PAID_IN_FULL},
            new S[] {S.DELINQUENT, S.ACTIVE},
            new S[] {S.DELINQUENT, S.PAID_IN_FULL},
            new S[] {S.PAID_IN_FULL, S.CLOSED});

    static Stream<Row> rows() {
        List<Row> rows = new ArrayList<>();
        for (S from : S.values()) {
            for (S to : S.values()) {
                boolean allowed = ALLOWED.stream().anyMatch(p -> p[0] == from && p[1] == to);
                rows.add(new Row(from, to, allowed));
            }
        }
        return rows.stream();
    }

    static final List<Consumer<Loan>> COMMANDS = List.of(
            l -> l.activate(D2),
            l -> l.applyPayment(new PaymentId(UUID.randomUUID()), eur("200.00"), FAR),
            l -> l.evaluateDelinquency(FAR, STRICT),
            l -> l.evaluateDelinquency(FAR, LENIENT),
            l -> l.close(FAR));

    @Test
    @DisplayName("the table has 25 rows")
    void table_has_25_rows() {
        assertThat(rows()).hasSize(25);
    }

    @ParameterizedTest(name = "{0}")
    @MethodSource("rows")
    @DisplayName("a target state is reached only when the transition is allowed")
    void transition(Row row) {
        int reached = 0;
        for (Consumer<Loan> command : COMMANDS) {
            Loan loan = loanIn(row.from());
            try {
                command.accept(loan);
                if (classify(loan.state()) == row.to() && row.from() != row.to()) {
                    reached++;
                }
            } catch (IllegalTransition expected) {
                assertThat(expected.from()).isEqualTo(loan.state().stateName());
            }
        }
        assertThat(reached).isEqualTo(row.allowed() ? 1 : 0);
    }
}
