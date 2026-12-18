package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.flywaydb.core.Flyway;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.jdbc.datasource.DataSourceTransactionManager;
import org.springframework.jdbc.datasource.DriverManagerDataSource;
import org.springframework.transaction.support.TransactionTemplate;
import org.testcontainers.containers.PostgreSQLContainer;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/** One Postgres 16 container per JVM; the real Flyway migrations run once, tables are emptied per test. */
final class PostgresTestSupport {

    static final Currency EUR = Currency.getInstance("EUR");
    static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16-alpine");
    static final DriverManagerDataSource DATA_SOURCE;
    static final JdbcClient JDBC;
    static final TransactionTemplate TX;

    static {
        POSTGRES.start();
        DATA_SOURCE = new DriverManagerDataSource(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(),
            POSTGRES.getPassword());
        Flyway.configure().dataSource(DATA_SOURCE)
            .locations("filesystem:../../infra/docker/db/migrations/loan").load().migrate();
        JDBC = JdbcClient.create(DATA_SOURCE);
        TX = new TransactionTemplate(new DataSourceTransactionManager(DATA_SOURCE));
    }

    private PostgresTestSupport() {
    }

    static void emptyTables() {
        JDBC.sql("TRUNCATE outbox, installments, loans, idempotency_keys").update();
    }

    static Loan draftLoan() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()),
            new Money(new BigDecimal("1000.50"), EUR), new InterestRate(new BigDecimal("6.5")), new Term(12),
            LocalDate.of(2030, 1, 1));
    }

    static long count(String table) {
        return JDBC.sql("SELECT count(*) FROM " + table).query(Long.class).single();
    }
}
