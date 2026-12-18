package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.flywaydb.core.Flyway;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.jdbc.datasource.DataSourceTransactionManager;
import org.springframework.jdbc.datasource.DriverManagerDataSource;
import org.springframework.transaction.support.TransactionTemplate;
import org.testcontainers.containers.PostgreSQLContainer;

import javax.sql.DataSource;
import java.nio.file.Path;

/** One Postgres 16 container for the whole test JVM, migrated with the real Flyway files (ADR-0018). */
final class PostgresSupport {

    static final Path MIGRATIONS = Path.of(System.getProperty("basedir", "."))
            .resolve("../../infra/docker/db/migrations/payments").toAbsolutePath().normalize();

    private static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16-alpine");
    private static DataSource dataSource;

    private PostgresSupport() {}

    static synchronized DataSource dataSource() {
        if (dataSource == null) {
            POSTGRES.start();
            Flyway.configure().dataSource(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(), POSTGRES.getPassword())
                    .locations("filesystem:" + MIGRATIONS).load().migrate();
            dataSource = new DriverManagerDataSource(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(),
                    POSTGRES.getPassword());
        }
        return dataSource;
    }

    static JdbcClient jdbc() {
        return JdbcClient.create(dataSource());
    }

    static TransactionTemplate transaction() {
        return new TransactionTemplate(new DataSourceTransactionManager(dataSource()));
    }
}
