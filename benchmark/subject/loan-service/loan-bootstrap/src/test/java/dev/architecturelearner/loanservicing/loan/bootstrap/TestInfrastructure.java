package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.testcontainers.containers.PostgreSQLContainer;
import org.testcontainers.kafka.KafkaContainer;

/** One Postgres 16 and one Kafka 3.8.0 per test JVM, started on first use and removed by Testcontainers' reaper. */
final class TestInfrastructure {

    private static final PostgreSQLContainer<?> POSTGRES = new PostgreSQLContainer<>("postgres:16")
            .withDatabaseName("loan_servicing").withUsername("loan_user").withPassword("loan_pass");
    private static final KafkaContainer KAFKA = new KafkaContainer("apache/kafka:3.8.0");

    private static boolean started;

    private TestInfrastructure() {
    }

    static synchronized void start() {
        if (!started) {
            POSTGRES.start();
            KAFKA.start();
            started = true;
        }
    }

    /** The contract's form (infra/CONTRACT.md), which the app's post-processor turns into a datasource. */
    static String databaseUrl() {
        start();
        return "postgres://" + POSTGRES.getUsername() + ":" + POSTGRES.getPassword() + "@" + POSTGRES.getHost() + ":"
                + POSTGRES.getMappedPort(PostgreSQLContainer.POSTGRESQL_PORT) + "/" + POSTGRES.getDatabaseName();
    }

    static String kafkaBootstrapServers() {
        start();
        return KAFKA.getBootstrapServers();
    }
}
