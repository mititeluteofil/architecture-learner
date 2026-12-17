package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore;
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
 * Entry point for the host application: {@code @Import} this to get the relay, the janitor and the two listeners.
 * Everything is switched off by {@code payments.messaging.enabled=false}, for tests that run without a broker.
 */
@Configuration(proxyBeanMethods = false)
@EnableScheduling
@ConditionalOnProperty(name = "payments.messaging.enabled", havingValue = "true", matchIfMissing = true)
public class MessagingAdapterConfiguration {

    @Bean
    NewTopic loanCommandsTopic() {
        return KafkaTopics.topic(KafkaTopics.LOAN_COMMANDS);
    }

    @Bean
    NewTopic loanRepliesTopic() {
        return KafkaTopics.topic(KafkaTopics.LOAN_REPLIES);
    }

    @Bean
    NewTopic loanEventsTopic() {
        return KafkaTopics.topic(KafkaTopics.LOAN_EVENTS);
    }

    @Bean
    NewTopic paymentEventsTopic() {
        return KafkaTopics.topic(KafkaTopics.PAYMENT_EVENTS);
    }

    @Bean
    NewTopic loanRepliesDeadLetterTopic() {
        return KafkaTopics.deadLetterOf(KafkaTopics.LOAN_REPLIES);
    }

    @Bean
    NewTopic loanEventsDeadLetterTopic() {
        return KafkaTopics.deadLetterOf(KafkaTopics.LOAN_EVENTS);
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
    LoanRepliesListener loanRepliesListener(HandleLoanReply handler, ObjectMapper mapper) {
        return new LoanRepliesListener(handler, mapper);
    }

    @Bean
    LoanEventsListener loanEventsListener(HandleLoanEvent handler, ObjectMapper mapper) {
        return new LoanEventsListener(handler, mapper);
    }

    /** Spring Boot hands the single {@link CommonErrorHandler} bean to its listener container factory. */
    @Bean
    CommonErrorHandler consumerErrorHandler(KafkaTemplate<String, String> kafka,
            @Value("${payments.messaging.retry.initial-interval:PT1S}") Duration initialInterval,
            @Value("${payments.messaging.retry.max-interval:PT30S}") Duration maxInterval,
            @Value("${payments.messaging.retry.attempts:5}") int attempts) {
        return ConsumerErrorHandling.errorHandler(kafka, initialInterval, maxInterval, attempts);
    }
}
