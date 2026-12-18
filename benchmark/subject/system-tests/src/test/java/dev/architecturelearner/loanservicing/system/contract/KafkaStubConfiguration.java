package dev.architecturelearner.loanservicing.system.contract;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.system.SystemTestEnvironment;
import org.apache.kafka.clients.producer.ProducerConfig;
import org.apache.kafka.common.serialization.StringSerializer;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.DefaultKafkaProducerFactory;
import org.springframework.kafka.core.KafkaTemplate;

import java.util.Map;

/**
 * The test context Stub Runner runs in: no application, just the Kafka transport for triggered stubs, pointing at
 * the shared test broker. (Deliberately not Spring Boot's Kafka auto-configuration: the context under test is not an
 * application and must not start listeners of its own.)
 */
@Configuration(proxyBeanMethods = false)
class KafkaStubConfiguration {

    @Bean
    ObjectMapper objectMapper() {
        return new ObjectMapper();
    }

    @Bean
    KafkaTemplate<String, String> stubKafkaTemplate() {
        return new KafkaTemplate<>(new DefaultKafkaProducerFactory<>(Map.of(
            ProducerConfig.BOOTSTRAP_SERVERS_CONFIG, SystemTestEnvironment.KAFKA.getBootstrapServers(),
            ProducerConfig.ACKS_CONFIG, "all",
            ProducerConfig.KEY_SERIALIZER_CLASS_CONFIG, StringSerializer.class,
            ProducerConfig.VALUE_SERIALIZER_CLASS_CONFIG, StringSerializer.class)));
    }

    /** One bean, both roles: Stub Runner asks the bean factory for a sender and a receiver. */
    @Bean
    KafkaStubTrigger kafkaStubTrigger(KafkaTemplate<String, String> stubKafkaTemplate, ObjectMapper mapper) {
        return new KafkaStubTrigger(stubKafkaTemplate, mapper);
    }
}
