package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanState;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.Test;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.LocalDate;
import java.util.List;
import java.util.Map;
import java.util.stream.Collectors;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcLoanRepositoryTest {

    private final JdbcClient jdbc = PostgresSupport.jdbc();
    private final TransactionTemplate tx = PostgresSupport.transaction();
    private final JdbcLoanRepository repository = new JdbcLoanRepository(jdbc);

    private void save(Loan loan) {
        tx.executeWithoutResult(s -> repository.save(loan));
    }

    private Loan load(LoanId id) {
        return repository.findById(id).orElseThrow();
    }

    @Test
    void migrationsCreateTheSpecifiedTables() {
        List<String> tables = jdbc.sql("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'")
                .query(String.class).list();
        assertThat(tables).contains("loans", "installments", "outbox", "idempotency_keys", "flyway_schema_history");
    }

    @Test
    void allFiveStatesRoundTrip() {
        Map<Class<? extends LoanState>, Loan> loans = List.of(LoanFixtures.draft(), LoanFixtures.active(),
                        LoanFixtures.delinquent(), LoanFixtures.paidInFull(), LoanFixtures.closed()).stream()
                .collect(Collectors.toMap(l -> l.state().getClass(), l -> l));
        assertThat(loans.keySet()).containsExactlyInAnyOrder(Draft.class, Active.class, Delinquent.class,
                PaidInFull.class, Closed.class);

        for (Loan original : loans.values()) {
            save(original);
            Loan loaded = load(original.id());
            assertThat(loaded.state()).isEqualTo(original.state());
            assertThat(loaded.borrower()).isEqualTo(original.borrower());
            assertThat(loaded.principal()).isEqualTo(original.principal());
            assertThat(loaded.rate()).isEqualTo(original.rate());
            assertThat(loaded.term()).isEqualTo(original.term());
            assertThat(loaded.schedule()).isEqualTo(original.schedule());
        }
        assertThat(loans.get(Delinquent.class).state()).isEqualTo(new Delinquent(LocalDate.of(2024, 3, 5), 33));
    }

    @Test
    void wholeNumberRatesComeBackWithoutPadding() {
        Loan loan = LoanFixtures.draft();
        Loan twelve = Loan.originate(LoanId.newId(), loan.borrower(), loan.principal(),
                InterestRate.ofPercent("12"), loan.term(),
                LocalDate.of(2024, 2, 1));
        save(twelve);
        assertThat(load(twelve.id()).rate().annualPercent().toPlainString()).isEqualTo("12");
    }

    @Test
    void missingLoanIsEmpty() {
        assertThat(repository.findById(LoanId.newId())).isEmpty();
    }

    @Test
    void aStaleSaveThrowsConcurrentModification() {
        Loan stored = LoanFixtures.active();
        save(stored);

        Loan first = load(stored.id());
        Loan second = load(stored.id());
        first.applyPayment(PaymentId.newId(), LoanFixtures.eur("100.00"), LocalDate.of(2024, 1, 10));
        second.applyPayment(PaymentId.newId(), LoanFixtures.eur("50.00"), LocalDate.of(2024, 1, 10));

        save(first);
        assertThatThrownBy(() -> save(second)).isInstanceOf(ConcurrentModification.class);
        // The loser changed nothing: the winner's payment is what is stored.
        assertThat(load(stored.id()).schedule()).isEqualTo(first.schedule());
    }

    @Test
    void onlyChangedInstallmentsAreRewritten() {
        Loan stored = LoanFixtures.active();
        save(stored);
        Map<Integer, String> before = rowVersions(stored.id());

        Loan loan = load(stored.id());
        var first = loan.schedule().installments().get(0);
        loan.applyPayment(PaymentId.newId(), first.interestDue(), LocalDate.of(2024, 1, 10));
        save(loan);
        Map<Integer, String> after = rowVersions(stored.id());

        assertThat(after.get(1)).isNotEqualTo(before.get(1));
        assertThat(after.get(2)).isEqualTo(before.get(2));
        assertThat(after.get(3)).isEqualTo(before.get(3));
        assertThat(load(stored.id()).schedule()).isEqualTo(loan.schedule());
    }

    private Map<Integer, String> rowVersions(LoanId id) {
        return jdbc.sql("SELECT number, xmin::text AS x FROM installments WHERE loan_id = :id")
                .param("id", id.value()).query((rs, i) -> Map.entry(rs.getInt("number"), rs.getString("x"))).list()
                .stream().collect(Collectors.toMap(Map.Entry::getKey, Map.Entry::getValue));
    }
}
