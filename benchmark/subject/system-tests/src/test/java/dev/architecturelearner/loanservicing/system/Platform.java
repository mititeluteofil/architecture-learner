package dev.architecturelearner.loanservicing.system;

import dev.architecturelearner.loanservicing.loan.bootstrap.LoanServiceApplication;
import dev.architecturelearner.loanservicing.payments.bootstrap.PaymentsServiceApplication;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.context.ConfigurableApplicationContext;
import org.testcontainers.containers.PostgreSQLContainer;
import org.testcontainers.kafka.KafkaContainer;
import org.testcontainers.utility.MountableFile;

import java.nio.file.Path;
import java.sql.Connection;
import java.sql.DriverManager;
import java.sql.PreparedStatement;
import java.sql.ResultSet;
import java.sql.SQLException;

/**
 * The deployment under test: one Postgres (the real {@code 01-schemas.sql}: two schemas, two users) and one Kafka
 * broker, with loan-service and payments-service each started in its own Spring context. Containers are shared by
 * the whole test JVM; the services are started and stopped by the tests.
 */
final class Platform {

    private static final Path ROOT = Path.of(System.getProperty("basedir", ".")).resolve("..").toAbsolutePath().normalize();
    private static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16-alpine")
            .withDatabaseName("loans").withUsername("postgres").withPassword("postgres")
            .withCopyFileToContainer(MountableFile.forHostPath(ROOT.resolve("infra/docker/db/init/01-schemas.sql")),
                    "/docker-entrypoint-initdb.d/01-schemas.sql");
    private static final KafkaContainer KAFKA = new KafkaContainer("apache/kafka:3.8.0");

    private Platform() {}

    static synchronized void startInfrastructure() {
        if (!POSTGRES.isRunning()) {
            POSTGRES.start();
        }
        if (!KAFKA.isRunning()) {
            KAFKA.start();
        }
    }

    static String jdbcUrl() {
        return POSTGRES.getJdbcUrl();
    }

    static Connection connect(String user) throws SQLException {
        return DriverManager.getConnection(jdbcUrl(), user, user.equals("postgres") ? "postgres" : user);
    }

    static ConfigurableApplicationContext startLoan() {
        startInfrastructure();
        return new SpringApplicationBuilder(LoanServiceApplication.class).run(arguments(
                "server.port=0", "spring.jmx.enabled=false",
                "spring.datasource.url=" + jdbcUrl(), "spring.datasource.username=loan", "spring.datasource.password=loan",
                "spring.flyway.locations=filesystem:" + ROOT.resolve("infra/docker/db/migrations/loan"),
                "spring.kafka.bootstrap-servers=" + KAFKA.getBootstrapServers(),
                "spring.kafka.consumer.group-id=loan-service",
                "loan.outbox.relay.interval=PT0.1S", "loan.messaging.retry.initial-interval=PT0.1S",
                "loan.messaging.retry.max-interval=PT0.5S"));
    }

    static ConfigurableApplicationContext startPayments() {
        startInfrastructure();
        return new SpringApplicationBuilder(PaymentsServiceApplication.class).run(arguments(
                PaymentsServiceApplication.CONFIG_NAME, "server.port=0", "spring.jmx.enabled=false",
                "spring.datasource.url=" + jdbcUrl(), "spring.datasource.username=payments",
                "spring.datasource.password=payments",
                "spring.flyway.locations=filesystem:" + ROOT.resolve("infra/docker/db/migrations/payments"),
                "spring.kafka.bootstrap-servers=" + KAFKA.getBootstrapServers(),
                "spring.kafka.consumer.group-id=payments-service",
                "payments.outbox.relay.interval=PT0.1S", "payments.messaging.retry.initial-interval=PT0.1S",
                "payments.messaging.retry.max-interval=PT0.5S",
                "payments.sagas.sweep-interval=PT0.5S", "payments.sagas.refund-interval=PT0.3S"));
    }

    /** Command-line arguments win over the services' own settings files, which are on the classpath too. */
    private static String[] arguments(String... properties) {
        return java.util.Arrays.stream(properties).map(p -> "--" + p).toArray(String[]::new);
    }

    static int port(ConfigurableApplicationContext context) {
        return Integer.parseInt(context.getEnvironment().getProperty("local.server.port"));
    }

    static long count(String user, String sql, Object... args) throws SQLException {
        try (Connection c = connect(user); PreparedStatement s = c.prepareStatement(sql)) {
            for (int i = 0; i < args.length; i++) {
                s.setObject(i + 1, args[i]);
            }
            try (ResultSet r = s.executeQuery()) {
                r.next();
                return r.getLong(1);
            }
        }
    }

    static void update(String user, String sql, Object... args) throws SQLException {
        try (Connection c = connect(user); PreparedStatement s = c.prepareStatement(sql)) {
            for (int i = 0; i < args.length; i++) {
                s.setObject(i + 1, args[i]);
            }
            s.executeUpdate();
        }
    }
}
