package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.zaxxer.hikari.HikariConfig;
import com.zaxxer.hikari.HikariDataSource;
import org.flywaydb.core.Flyway;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.jdbc.datasource.DataSourceTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;
import org.testcontainers.containers.PostgreSQLContainer;

import java.nio.file.Path;
import java.time.Clock;
import java.util.function.Supplier;

/**
 * One Postgres 16 container per test JVM, migrated with the real files from {@code infra/docker/db/migrations/payments}
 * into the {@code payments} schema (ADR-0018, ADR-0022). Each test class builds a fixture and calls {@link #clean()}.
 */
final class PostgresFixture {

    static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16");
    static final HikariDataSource DATA_SOURCE;

    static {
        POSTGRES.start();
        String migrations = Path.of("../../infra/docker/db/migrations/payments").toAbsolutePath().normalize().toString();
        Flyway.configure()
                .dataSource(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(), POSTGRES.getPassword())
                .schemas("payments")
                .defaultSchema("payments")
                .locations("filesystem:" + migrations)
                .load()
                .migrate();
        HikariConfig config = new HikariConfig();
        config.setJdbcUrl(POSTGRES.getJdbcUrl() + "&currentSchema=payments");
        config.setUsername(POSTGRES.getUsername());
        config.setPassword(POSTGRES.getPassword());
        config.setMaximumPoolSize(10);
        DATA_SOURCE = new HikariDataSource(config);
    }

    final Clock clock = Clock.systemUTC();
    final JdbcClient jdbc = JdbcClient.create(DATA_SOURCE);
    final DataSourceTransactionManager transactionManager = new DataSourceTransactionManager(DATA_SOURCE);
    final TransactionTemplate tx = new TransactionTemplate(transactionManager);
    final JdbcPaymentRepository payments = new JdbcPaymentRepository(jdbc, clock);
    final JdbcSagaRepository sagas = new JdbcSagaRepository(jdbc, clock);
    final JdbcRefundRequests refunds = new JdbcRefundRequests(jdbc, clock);
    final JdbcInbox inbox = new JdbcInbox(jdbc, clock);
    final JdbcLoanViews loanViews = new JdbcLoanViews(jdbc, clock);
    final PaymentOutboxWriter messages = new PaymentOutboxWriter(jdbc);
    final JdbcOutbox outbox = new JdbcOutbox(jdbc);

    JdbcIdempotencyStore idempotencyStore(Clock clock) {
        return new JdbcIdempotencyStore(jdbc, transactionManager, clock);
    }

    void clean() {
        jdbc.sql("TRUNCATE outbox, inbox, idempotency_keys, loan_view, refunds, payment_sagas, payments").update();
    }

    <T> T inTx(Supplier<T> action) {
        return tx.execute(status -> action.get());
    }

    void inTx(Runnable action) {
        tx.executeWithoutResult(status -> action.run());
    }

    long count(String table) {
        return jdbc.sql("SELECT count(*) FROM " + table).query(Long.class).single();
    }
}
