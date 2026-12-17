package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.service.OriginateLoanService;
import dev.architecturelearner.loanservicing.loan.domain.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.LocalDate;
import java.util.List;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.EUR;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.JDBC;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.TX;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.count;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.draftLoan;
import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcLoanRepositoryTest {

    private final JdbcLoanRepository repository = new JdbcLoanRepository(JDBC, Clock.systemUTC());

    @BeforeEach
    void clean() {
        PostgresTestSupport.emptyTables();
    }

    @Test
    void migrationsCreateTheTables() {
        List<String> tables = JDBC.sql("SELECT table_name FROM information_schema.tables "
            + "WHERE table_schema = 'public' ORDER BY table_name").query(String.class).list();

        assertThat(tables).contains("loans", "installments", "outbox", "idempotency_keys", "flyway_schema_history");
    }

    @Test
    void saveThenLoadRoundTripsTheAggregate() {
        Loan loan = draftLoan();
        loan.activate(LocalDate.of(2029, 12, 1));
        loan.applyPayment(new PaymentId(UUID.randomUUID()), new Money(new BigDecimal("100.25"), EUR),
            LocalDate.of(2030, 1, 2));

        repository.save(loan);
        Loan loaded = repository.findById(loan.id()).orElseThrow();

        assertThat(loaded).isEqualTo(loan);
        assertThat(loaded.borrower()).isEqualTo(loan.borrower());
        assertThat(loaded.principal()).isEqualTo(loan.principal());
        assertThat(loaded.rate()).isEqualTo(loan.rate());
        assertThat(loaded.term()).isEqualTo(loan.term());
        assertThat(loaded.state()).isEqualTo(new Active(LocalDate.of(2029, 12, 1)));
        assertThat(loaded.schedule()).isEqualTo(loan.schedule());
        assertThat(loaded.outstandingBalance()).isEqualTo(loan.outstandingBalance());
        assertThat(loaded.pullEvents()).isEmpty();
    }

    @Test
    void unknownLoanIsAbsent() {
        assertThat(repository.findById(draftLoan().id())).isEmpty();
    }

    @Test
    void versionStartsAtOneAndGrowsByOnePerSave() {
        Loan loan = draftLoan();
        assertThat(loan.version()).isZero();

        repository.save(loan);
        assertThat(loan.version()).isEqualTo(1);

        loan.activate(LocalDate.of(2029, 12, 1));
        repository.save(loan);

        assertThat(loan.version()).isEqualTo(2);
        assertThat(repository.findById(loan.id()).orElseThrow().version()).isEqualTo(2);
    }

    @Test
    void onlyChangedInstallmentsAreRewritten() {
        Loan loan = draftLoan();
        repository.save(loan);
        loan.activate(LocalDate.of(2029, 12, 1));
        loan.applyPayment(new PaymentId(UUID.randomUUID()), new Money(new BigDecimal("50"), EUR),
            LocalDate.of(2030, 1, 2));
        repository.save(loan);

        assertThat(count("installments")).isEqualTo(12);
        assertThat(repository.findById(loan.id()).orElseThrow().schedule()).isEqualTo(loan.schedule());
    }

    @Test
    void saveFromAStaleCopyThrowsConcurrentModification() {
        Loan original = draftLoan();
        repository.save(original);
        Loan first = repository.findById(original.id()).orElseThrow();
        Loan stale = repository.findById(original.id()).orElseThrow();
        first.activate(LocalDate.of(2029, 12, 1));
        repository.save(first);

        stale.activate(LocalDate.of(2029, 12, 2));

        assertThatThrownBy(() -> repository.save(stale)).isInstanceOf(ConcurrentModification.class);
        assertThat(repository.findById(original.id()).orElseThrow().state())
            .isEqualTo(new Active(LocalDate.of(2029, 12, 1)));
    }

    @Test
    void savingANewLoanTwiceIsAConflict() {
        Loan loan = draftLoan();
        repository.save(loan);

        Loan duplicate = Loan.originate(loan.id(), loan.borrower(), loan.principal(), loan.rate(), loan.term(),
            LocalDate.of(2030, 1, 1));

        assertThatThrownBy(() -> repository.save(duplicate)).isInstanceOf(ConcurrentModification.class);
    }

    @Test
    void aFailedSaveLeavesNoOutboxRow() {
        Loan loan = draftLoan();
        repository.save(loan);
        Loan stale = repository.findById(loan.id()).orElseThrow();
        Loan fresh = repository.findById(loan.id()).orElseThrow();
        fresh.activate(LocalDate.of(2029, 12, 1));
        repository.save(fresh);
        long outboxBefore = count("outbox");

        var publisher = new OutboxWriter(JDBC, Clock.systemUTC(), PersistenceFixtures.serializer());
        stale.activate(LocalDate.of(2029, 12, 2));
        assertThatThrownBy(() -> TX.executeWithoutResult(status -> {
            repository.save(stale);
            publisher.publish(stale.pullEvents());
        })).isInstanceOf(ConcurrentModification.class);

        assertThat(count("outbox")).isEqualTo(outboxBefore);
    }

    @Test
    void aFailedOutboxInsertMeansTheLoanIsNotSaved() {
        var failing = new OutboxWriter(JDBC, Clock.systemUTC(), event -> {
            throw new IllegalStateException("serializer down");
        });
        var service = new OriginateLoanService(repository, failing);
        var command = new dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan.Command(
            draftLoan().borrower(), new Money(new BigDecimal("500"), EUR),
            new dev.architecturelearner.loanservicing.loan.domain.model.InterestRate(new BigDecimal("5")),
            new dev.architecturelearner.loanservicing.loan.domain.model.Term(6), LocalDate.of(2030, 1, 1));

        assertThatThrownBy(() -> TX.execute(status -> service.originate(command)))
            .isInstanceOf(IllegalStateException.class);

        assertThat(count("loans")).isZero();
        assertThat(count("installments")).isZero();
        assertThat(count("outbox")).isZero();
    }

    @Test
    void aSuccessfulCommandCommitsLoanAndOutboxTogether() {
        var writer = new OutboxWriter(JDBC, Clock.systemUTC(), PersistenceFixtures.serializer());
        Loan loan = draftLoan();

        TX.executeWithoutResult(status -> {
            repository.save(loan);
            writer.publish(loan.pullEvents());
        });

        assertThat(count("loans")).isEqualTo(1);
        assertThat(count("outbox")).isEqualTo(1);
    }
}
