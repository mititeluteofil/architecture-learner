package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.springframework.boot.SpringApplication;
import org.springframework.boot.env.EnvironmentPostProcessor;
import org.springframework.core.Ordered;
import org.springframework.core.env.ConfigurableEnvironment;
import org.springframework.core.env.MapPropertySource;
import org.springframework.core.env.StandardEnvironment;

import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Lets every payments test that starts the whole application run with no database or Kafka settings of its own: it
 * starts the shared containers, provides {@code DATABASE_URL} (as {@code payments_user}) and
 * {@code KAFKA_BOOTSTRAP_SERVERS}, applies the real payments migrations, and makes the relay, the sweeper and the
 * refund worker idle in effect (an hour between runs). It acts only when the application is payments-service: the
 * system test runs loan-service in the same JVM and gives it its own settings. Command-line arguments rank above this.
 */
public class TestInfrastructureEnvironmentPostProcessor implements EnvironmentPostProcessor, Ordered {

    @Override
    public void postProcessEnvironment(ConfigurableEnvironment environment, SpringApplication application) {
        if (!"payments-service".equals(environment.getProperty("spring.application.name"))) {
            return;
        }
        Map<String, Object> properties = new LinkedHashMap<>();
        properties.put("DATABASE_URL", TestInfrastructure.paymentsDatabaseUrl());
        properties.put("KAFKA_BOOTSTRAP_SERVERS", TestInfrastructure.kafkaBootstrapServers());
        properties.put("spring.flyway.enabled", "true");
        properties.put("spring.flyway.schemas", "payments");
        properties.put("spring.flyway.default-schema", "payments");
        properties.put("spring.flyway.locations", "filesystem:" + TestInfrastructure.migrations("payments"));
        properties.put("payments.outbox.relay.initial-delay", "PT1H");
        properties.put("payments.outbox.relay.interval", "PT1H");
        properties.put("payments.outbox.janitor.initial-delay", "PT1H");
        properties.put("payments.saga.sweep-initial-delay", "PT1H");
        properties.put("payments.saga.sweep-interval", "PT1H");
        properties.put("payments.refunds.initial-delay", "PT1H");
        properties.put("payments.refunds.interval", "PT1H");
        // Above payments.yml, below command-line arguments and system properties.
        environment.getPropertySources().addAfter(StandardEnvironment.SYSTEM_ENVIRONMENT_PROPERTY_SOURCE_NAME,
                new MapPropertySource("testInfrastructure", properties));
    }

    /** After the config files are loaded, before the application's DatabaseUrlEnvironmentPostProcessor. */
    @Override
    public int getOrder() {
        return Ordered.LOWEST_PRECEDENCE - 200;
    }
}
