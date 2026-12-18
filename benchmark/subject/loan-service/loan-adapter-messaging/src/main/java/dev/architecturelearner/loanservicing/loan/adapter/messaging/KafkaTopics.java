package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.config.TopicBuilder;

/**
 * Topic names and layout (ADR-0021): {@code <context>.<kind>.v1}, 6 partitions, keyed by loan id. Loan-service
 * publishes {@code loan.events.v1} and {@code loan.replies.v1} and consumes {@code loan.commands.v1}; messages
 * it cannot process end on {@code loan.commands.v1.dlt} (ADR-0024).
 */
@Configuration(proxyBeanMethods = false)
public class KafkaTopics {

    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final String LOAN_COMMANDS = "loan.commands.v1";
    public static final String LOAN_REPLIES = "loan.replies.v1";
    public static final String DEAD_LETTER_SUFFIX = ".dlt";
    public static final String LOAN_COMMANDS_DLT = LOAN_COMMANDS + DEAD_LETTER_SUFFIX;
    public static final int PARTITIONS = 6;

    @Bean
    NewTopic loanEventsTopic() {
        return TopicBuilder.name(LOAN_EVENTS).partitions(PARTITIONS).build();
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
    NewTopic loanCommandsDeadLetterTopic() {
        return TopicBuilder.name(LOAN_COMMANDS_DLT).partitions(PARTITIONS).build();
    }
}
