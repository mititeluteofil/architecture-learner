package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.HandleApplyPaymentCommand;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore;
import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.listener.CommonErrorHandler;
import org.springframework.scheduling.annotation.EnableScheduling;

import java.time.Clock;
import java.time.Duration;

/**
 * Entry point for the host application: {@code @Import} this to get the relay, the janitor and the command listener.
 * Everything is switched off by {@code loan.messaging.enabled=false}, for tests and tools that run without a broker.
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
    NewTopic loanCommandsTopic() {
        return KafkaTopics.loanCommands();
    }

    @Bean
    NewTopic loanCommandsDeadLetterTopic() {
        return KafkaTopics.deadLetterOf(KafkaTopics.LOAN_COMMANDS);
    }

    @Bean
    NewTopic loanRepliesTopic() {
        return KafkaTopics.loanReplies();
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
        return new OutboxRelay(store, sender, serializer, message -> KafkaTopics.topicFor(message.eventType()));
    }

    @Bean
    OutboxJanitor outboxJanitor(OutboxStore store, Clock clock) {
        return new OutboxJanitor(store, clock);
    }

    @Bean
    LoanCommandsListener loanCommandsListener(HandleApplyPaymentCommand handler, ObjectMapper mapper) {
        return new LoanCommandsListener(handler, mapper);
    }

    /** Spring Boot hands the single {@link CommonErrorHandler} bean to its listener container factory. */
    @Bean
    CommonErrorHandler loanCommandsErrorHandler(KafkaTemplate<String, String> kafka,
            @Value("${loan.messaging.retry.initial-interval:PT1S}") Duration initialInterval,
            @Value("${loan.messaging.retry.max-interval:PT30S}") Duration maxInterval,
            @Value("${loan.messaging.retry.attempts:5}") int attempts) {
        return CommandErrorHandling.errorHandler(kafka, initialInterval, maxInterval, attempts);
    }
}
