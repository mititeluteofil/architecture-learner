package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore;
import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.scheduling.annotation.EnableScheduling;

import java.time.Clock;

/**
 * Entry point for the host application: {@code @Import} this to get the relay and the janitor. Everything is switched
 * off by {@code loan.messaging.enabled=false}, for tests and tools that run without a broker.
 */
@Configuration(proxyBeanMethods = false)
@EnableScheduling
@ConditionalOnProperty(name = "loan.messaging.enabled", havingValue = "true", matchIfMissing = true)
public class MessagingAdapterConfiguration {

    @Bean
    NewTopic loanEventsTopic() {
        return KafkaTopics.loanEvents();
    }

    @Bean
    EventSender eventSender(KafkaTemplate<String, String> kafka) {
        return new KafkaEventSender(kafka);
    }

    @Bean
    EventEnvelopeSerializer eventEnvelopeSerializer(ObjectMapper mapper) {
        return new EventEnvelopeSerializer(mapper);
    }

    @Bean
    OutboxRelay outboxRelay(OutboxStore store, EventSender sender, EventEnvelopeSerializer serializer) {
        return new OutboxRelay(store, sender, serializer, KafkaTopics.LOAN_EVENTS);
    }

    @Bean
    OutboxJanitor outboxJanitor(OutboxStore store, Clock clock) {
        return new OutboxJanitor(store, clock);
    }
}
