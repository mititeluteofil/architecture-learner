package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.flywaydb.core.Flyway;
import org.testcontainers.containers.PostgreSQLContainer;
import org.testcontainers.kafka.KafkaContainer;

import java.nio.file.Path;
import java.sql.Connection;
import java.sql.DriverManager;
import java.sql.SQLException;
import java.sql.Statement;

/**
 * One Postgres 16 and one Kafka 3.8.0 per test JVM, started on first use and removed by Testcontainers' reaper.
 * The database has two users, as in ADR-0022: {@code loan_user} (the container's owner) for loan-service and
 * {@code payments_user}, who owns only the {@code payments} schema, for payments-service.
 */
public final class TestInfrastructure {

    public static final String PAYMENTS_USER = "payments_user";
    public static final String PAYMENTS_PASSWORD = "payments_pass";

    private static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16")
            .withDatabaseName("loan_servicing").withUsername("loan_user").withPassword("loan_pass");
    private static final KafkaContainer KAFKA = new KafkaContainer("apache/kafka:3.8.0");

    private static boolean started;

    private TestInfrastructure() {
    }

    public static synchronized void start() {
        if (started) {
            return;
        }
        POSTGRES.start();
        KAFKA.start();
        try (Connection connection = DriverManager.getConnection(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(),
                POSTGRES.getPassword()); Statement statement = connection.createStatement()) {
            statement.execute("CREATE ROLE " + PAYMENTS_USER + " LOGIN PASSWORD '" + PAYMENTS_PASSWORD + "'");
            statement.execute("CREATE SCHEMA payments AUTHORIZATION " + PAYMENTS_USER);
            statement.execute("ALTER ROLE " + PAYMENTS_USER + " SET search_path TO payments");
        } catch (SQLException e) {
            throw new IllegalStateException("Cannot create the payments user and schema", e);
        }
        started = true;
    }

    /** Applies the loan migrations as loan_user; idempotent, like the loan application's own Flyway. */
    public static void migrateLoanSchema() {
        start();
        Flyway.configure()
                .dataSource(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(), POSTGRES.getPassword())
                .locations("filesystem:" + migrations("loan"))
                .load().migrate();
    }

    public static String migrations(String context) {
        return Path.of("../../infra/docker/db/migrations/" + context).toAbsolutePath().normalize().toString();
    }

    /** The contract's form (infra/CONTRACT.md) for loan-service. */
    public static String loanDatabaseUrl() {
        start();
        return url(POSTGRES.getUsername(), POSTGRES.getPassword(), "");
    }

    /** The same for payments-service: its own user, and its own schema as the default. */
    public static String paymentsDatabaseUrl() {
        start();
        return url(PAYMENTS_USER, PAYMENTS_PASSWORD, "?currentSchema=payments");
    }

    private static String url(String user, String password, String query) {
        return "postgres://" + user + ":" + password + "@" + POSTGRES.getHost() + ":"
                + POSTGRES.getMappedPort(PostgreSQLContainer.POSTGRESQL_PORT) + "/" + POSTGRES.getDatabaseName() + query;
    }

    /** A JDBC connection of the container's owner, for looking at both services' tables. */
    public static Connection ownerConnection() throws SQLException {
        start();
        return DriverManager.getConnection(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(), POSTGRES.getPassword());
    }

    public static Connection paymentsConnection() throws SQLException {
        start();
        return DriverManager.getConnection(POSTGRES.getJdbcUrl(), PAYMENTS_USER, PAYMENTS_PASSWORD);
    }

    public static String ownerJdbcUrl() {
        start();
        return POSTGRES.getJdbcUrl();
    }

    public static String ownerUser() {
        return POSTGRES.getUsername();
    }

    public static String ownerPassword() {
        return POSTGRES.getPassword();
    }

    public static String kafkaBootstrapServers() {
        start();
        return KAFKA.getBootstrapServers();
    }
}
