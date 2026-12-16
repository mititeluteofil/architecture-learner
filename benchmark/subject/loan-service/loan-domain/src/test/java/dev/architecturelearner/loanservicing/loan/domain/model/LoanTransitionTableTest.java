package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.MethodSource;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.function.Function;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Loan transition table (ADR-0003 plus cure)")
class LoanTransitionTableTest {

    static final LocalDate DAY = LocalDate.of(2025, 3, 1);
    static final Currency EUR = Currency.getInstance("EUR");

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("10"),
            new InterestRate(BigDecimal.ZERO), new Term(1), DAY.plusMonths(1));
    }

    static Loan activated(Loan loan) {
        loan.activate(DAY);
        return loan;
    }

    static Loan paid(Loan loan) {
        loan.applyPayment(new PaymentId(UUID.randomUUID()), eur("10"), DAY);
        return loan;
    }

    static final Map<String, Function<Loan, Loan>> COMMANDS = new LinkedHashMap<>();
    static final Map<String, Supplier> STATES = new LinkedHashMap<>();

    interface Supplier {
        Loan get();
    }

    static {
        COMMANDS.put("activate", l -> { l.activate(DAY); return l; });
        COMMANDS.put("markDelinquent", l -> { l.markDelinquent(DAY, 3); return l; });
        COMMANDS.put("cure", l -> { l.cure(DAY); return l; });
        COMMANDS.put("applyPayment", l -> { paid(l); return l; });
        COMMANDS.put("close", l -> { l.close(DAY); return l; });

        STATES.put("Draft", () -> draft());
        STATES.put("Active", () -> activated(draft()));
        STATES.put("Delinquent", () -> {
            Loan loan = activated(draft());
            loan.markDelinquent(DAY, 3);
            return loan;
        });
        STATES.put("PaidInFull", () -> paid(activated(draft())));
        STATES.put("Closed", () -> {
            Loan loan = paid(activated(draft()));
            loan.close(DAY);
            return loan;
        });
    }

    /** from-state, command, resulting state name or null when refused. */
    static final Map<String, String> ALLOWED = Map.of(
        "Draft/activate", "Active",
        "Active/markDelinquent", "Delinquent",
        "Delinquent/cure", "Active",
        "Active/applyPayment", "PaidInFull",
        "Delinquent/applyPayment", "PaidInFull",
        "PaidInFull/close", "Closed");

    record Row(String from, String command, String expectedTo) {
        @Override
        public String toString() {
            return from + " --" + command + "--> " + (expectedTo == null ? "refused" : expectedTo);
        }
    }

    static Stream<Row> rows() {
        return STATES.keySet().stream().flatMap(from -> COMMANDS.keySet().stream()
            .map(cmd -> new Row(from, cmd, ALLOWED.get(from + "/" + cmd))));
    }

    @ParameterizedTest(name = "{0}")
    @MethodSource("rows")
    void every_state_and_command(Row row) {
        Loan loan = STATES.get(row.from()).get();
        Function<Loan, Loan> command = COMMANDS.get(row.command());
        if (row.expectedTo() == null) {
            assertThatThrownBy(() -> command.apply(loan))
                .isInstanceOfSatisfying(IllegalTransition.class, e -> {
                    assertThat(e.code()).isEqualTo("illegal-transition");
                    assertThat(e.from()).isEqualTo(row.from());
                });
        } else {
            assertThat(command.apply(loan).state().getClass().getSimpleName()).isEqualTo(row.expectedTo());
        }
    }

    @Test
    @DisplayName("the table has 25 rows")
    void has_25_rows() {
        assertThat(rows().count()).isEqualTo(25);
    }

    @Test
    @DisplayName("allowed (from, to) pairs are exactly the ADR-0003 table plus cure")
    void allowed_pairs_match_adr() {
        Set<String> pairs = new LinkedHashSet<>();
        rows().filter(r -> r.expectedTo() != null).forEach(r -> pairs.add(r.from() + "->" + r.expectedTo()));
        assertThat(pairs).containsExactlyInAnyOrderElementsOf(List.of(
            "Draft->Active",
            "Active->Delinquent", "Active->PaidInFull",
            "Delinquent->Active", "Delinquent->PaidInFull",
            "PaidInFull->Closed"));

        // observed behaviour agrees with the expectations above
        Set<String> observed = new LinkedHashSet<>();
        for (String from : STATES.keySet()) {
            for (Function<Loan, Loan> command : COMMANDS.values()) {
                try {
                    Loan result = command.apply(STATES.get(from).get());
                    observed.add(from + "->" + result.state().getClass().getSimpleName());
                } catch (IllegalTransition refused) {
                    // not an allowed move
                }
            }
        }
        assertThat(observed).isEqualTo(pairs);
    }
}
