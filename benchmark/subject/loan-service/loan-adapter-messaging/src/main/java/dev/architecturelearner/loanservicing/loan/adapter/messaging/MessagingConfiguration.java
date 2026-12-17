package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaTemplate;

import java.time.Clock;
import java.time.Duration;

@Configuration(proxyBeanMethods = false)
public class MessagingConfiguration {

    @Bean
    EventEnvelopeSerializer eventEnvelopeSerializer(ObjectMapper mapper) {
        return new EventEnvelopeSerializer(mapper);
    }

    @Bean
    OutboxRelay outboxRelay(OutboxSource source, EventEnvelopeSerializer envelopes,
                            KafkaTemplate<String, String> kafka) {
        return new OutboxRelay(source, envelopes, kafka, Duration.ofSeconds(10));
    }

    @Bean
    OutboxJanitor outboxJanitor(OutboxSource source, Clock clock) {
        return new OutboxJanitor(source, clock);
    }

    /** Only created where the relay runs, so an app without a broker does not try to reach one at start-up. */
    @Bean
    @ConditionalOnProperty(name = "loan.outbox.relay.enabled", havingValue = "true", matchIfMissing = true)
    NewTopic loanEventsTopic() {
        return KafkaTopics.loanEvents();
    }
}
