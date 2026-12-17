package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.flywaydb.core.Flyway;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.jdbc.datasource.DataSourceTransactionManager;
import org.springframework.jdbc.datasource.DriverManagerDataSource;
import org.springframework.transaction.support.TransactionTemplate;
import org.testcontainers.containers.PostgreSQLContainer;

/** One Postgres 16 container per JVM; the real migrations run into the {@code payments} schema, like in the app. */
final class PostgresTestSupport {

    static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16-alpine");
    static final DriverManagerDataSource DATA_SOURCE;
    static final JdbcClient JDBC;
    static final TransactionTemplate TX;

    static {
        POSTGRES.start();
        DATA_SOURCE = new DriverManagerDataSource(POSTGRES.getJdbcUrl() + "&currentSchema=payments",
            POSTGRES.getUsername(), POSTGRES.getPassword());
        Flyway.configure().dataSource(DATA_SOURCE).schemas("payments")
            .locations("filesystem:../../infra/docker/db/migrations/payments").load().migrate();
        JDBC = JdbcClient.create(DATA_SOURCE);
        TX = new TransactionTemplate(new DataSourceTransactionManager(DATA_SOURCE));
    }

    private PostgresTestSupport() {
    }

    static void emptyTables() {
        JDBC.sql("TRUNCATE refunds, payment_sagas, payments, outbox, inbox, loan_view CASCADE").update();
    }

    static long count(String table) {
        return JDBC.sql("SELECT count(*) FROM " + table).query(Long.class).single();
    }
}
