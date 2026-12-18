package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.config.TopicBuilder;

/**
 * Topic names and layout (ADR-0021): {@code <context>.<kind>.v1}, 6 partitions, keyed by loan id. Payments-service
 * publishes {@code payment.events.v1} and {@code loan.commands.v1}, and consumes {@code loan.replies.v1} and
 * {@code loan.events.v1}; what it cannot process ends on the matching {@code .dlt} topic (ADR-0024). It also
 * declares the topics it consumes, so it can start before loan-service; declaring a topic twice is harmless.
 */
@Configuration(proxyBeanMethods = false)
public class KafkaTopics {

    public static final String PAYMENT_EVENTS = "payment.events.v1";
    public static final String LOAN_COMMANDS = "loan.commands.v1";
    public static final String LOAN_REPLIES = "loan.replies.v1";
    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final String DEAD_LETTER_SUFFIX = ".dlt";
    public static final int PARTITIONS = 6;

    @Bean
    NewTopic paymentEventsTopic() {
        return TopicBuilder.name(PAYMENT_EVENTS).partitions(PARTITIONS).build();
    }

    @Bean
    NewTopic loanCommandsTopic() {
        return TopicBuilder.name(LOAN_COMMANDS).partitions(PARTITIONS).build();
    }

    @Bean
    NewTopic loanRepliesTopic() {
        return TopicBuilder.name(LOAN_REPLIES).partitions(PARTITIONS).build();
    }

    @Bean
    NewTopic loanEventsTopic() {
        return TopicBuilder.name(LOAN_EVENTS).partitions(PARTITIONS).build();
    }

    @Bean
    NewTopic loanRepliesDeadLetterTopic() {
        return TopicBuilder.name(LOAN_REPLIES + DEAD_LETTER_SUFFIX).partitions(PARTITIONS).build();
    }

    @Bean
    NewTopic loanEventsDeadLetterTopic() {
        return TopicBuilder.name(LOAN_EVENTS + DEAD_LETTER_SUFFIX).partitions(PARTITIONS).build();
    }
}
