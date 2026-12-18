package dev.architecturelearner.loanservicing.system;

import dev.architecturelearner.loanservicing.loan.LoanServiceApplication;
import dev.architecturelearner.loanservicing.payments.PaymentsServiceApplication;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.jdbc.datasource.DriverManagerDataSource;
import org.testcontainers.containers.PostgreSQLContainer;
import org.testcontainers.kafka.KafkaContainer;
import org.testcontainers.utility.MountableFile;

import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;

/**
 * One Postgres and one Kafka for the whole test JVM, and the two services started as separate Spring contexts in it
 * (separate datasources, separate configuration files, separate consumer groups), the way two deployments would be.
 */
public final class SystemTestEnvironment {

    public static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16-alpine")
        .withCopyFileToContainer(MountableFile.forHostPath(Path.of("../infra/docker/db/init/01-payments-role.sql")),
            "/docker-entrypoint-initdb.d/01-payments-role.sql");
    public static final KafkaContainer KAFKA = new KafkaContainer("apache/kafka:3.8.0");

    static {
        POSTGRES.start();
        KAFKA.start();
    }

    private SystemTestEnvironment() {
    }

    /** The container's superuser: sees both schemas, so tests can check what each service stored. */
    public static JdbcClient admin() {
        return JdbcClient.create(new DriverManagerDataSource(POSTGRES.getJdbcUrl(), POSTGRES.getUsername(),
            POSTGRES.getPassword()));
    }

    /** loan-service as the superuser (the compose setup does the same), in schema {@code loan}. */
    public static ConfigurableApplicationContext startLoanService(String... extraArgs) {
        List<String> args = new ArrayList<>(List.of(
            "--server.port=0",
            "--spring.datasource.url=" + POSTGRES.getJdbcUrl(),
            "--spring.datasource.username=" + POSTGRES.getUsername(),
            "--spring.datasource.password=" + POSTGRES.getPassword(),
            "--spring.flyway.locations=filesystem:../infra/docker/db/migrations/loan",
            "--spring.kafka.bootstrap-servers=" + KAFKA.getBootstrapServers(),
            "--loan.outbox.relay.interval-ms=200"));
        args.addAll(List.of(extraArgs));
        return new SpringApplicationBuilder(LoanServiceApplication.class).run(args.toArray(String[]::new));
    }

    /**
     * payments-service as its own database user in schema {@code payments}. The saga waits a few seconds, not five
     * minutes, so the test can watch the sweeper resend.
     */
    public static ConfigurableApplicationContext startPaymentsService(String... extraArgs) {
        List<String> args = new ArrayList<>(List.of(
            "--server.port=0",
            "--spring.datasource.url=" + POSTGRES.getJdbcUrl(),
            "--spring.datasource.username=payments",
            "--spring.datasource.password=payments",
            "--spring.flyway.locations=filesystem:../infra/docker/db/migrations/payments",
            "--spring.kafka.bootstrap-servers=" + KAFKA.getBootstrapServers(),
            "--payments.outbox.relay.interval-ms=200",
            "--payments.sweeper.interval-ms=500",
            "--payments.refunds.interval-ms=300",
            "--payments.saga.timeout=PT4S",
            "--payments.saga.max-resends=20"));
        args.addAll(List.of(extraArgs));
        return new SpringApplicationBuilder(PaymentsServiceApplication.class)
            .properties(PaymentsServiceApplication.CONFIG_NAME).run(args.toArray(String[]::new));
    }

    public static int port(ConfigurableApplicationContext context) {
        return Integer.parseInt(context.getEnvironment().getProperty("local.server.port"));
    }
}
