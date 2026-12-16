package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.springframework.boot.SpringApplication;
import org.springframework.boot.env.EnvironmentPostProcessor;
import org.springframework.core.Ordered;
import org.springframework.core.env.ConfigurableEnvironment;
import org.springframework.core.env.MapPropertySource;
import org.springframework.core.env.StandardEnvironment;

import java.nio.file.Path;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Lets every test that starts the whole application run with no database or Kafka settings of its own: it starts the
 * shared containers and provides the contract's {@code DATABASE_URL} and {@code KAFKA_BOOTSTRAP_SERVERS}, applies
 * the real migrations, and switches the relay and janitor off in effect (an hour between runs). A test that wants the
 * relay calls it directly, or overrides {@code loan.outbox.relay.*} on the command line, which ranks above this.
 */
public class TestInfrastructureEnvironmentPostProcessor implements EnvironmentPostProcessor, Ordered {

    @Override
    public void postProcessEnvironment(ConfigurableEnvironment environment, SpringApplication application) {
        Map<String, Object> properties = new LinkedHashMap<>();
        properties.put("DATABASE_URL", TestInfrastructure.databaseUrl());
        properties.put("KAFKA_BOOTSTRAP_SERVERS", TestInfrastructure.kafkaBootstrapServers());
        properties.put("spring.flyway.enabled", "true");
        properties.put("spring.flyway.locations", "filesystem:"
                + Path.of("../../infra/docker/db/migrations/loan").toAbsolutePath().normalize());
        properties.put("loan.outbox.relay.initial-delay", "PT1H");
        properties.put("loan.outbox.relay.interval", "PT1H");
        properties.put("loan.outbox.janitor.initial-delay", "PT1H");
        // Above application.yml, below command-line arguments and system properties.
        environment.getPropertySources().addAfter(StandardEnvironment.SYSTEM_ENVIRONMENT_PROPERTY_SOURCE_NAME,
                new MapPropertySource("testInfrastructure", properties));
    }

    /** Before the application's DatabaseUrlEnvironmentPostProcessor, which reads DATABASE_URL. */
    @Override
    public int getOrder() {
        return Ordered.LOWEST_PRECEDENCE - 200;
    }
}
