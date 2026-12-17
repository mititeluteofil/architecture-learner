package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.kafka.config.TopicBuilder;

import java.util.List;

/** Topics are {@code <context>.<kind>.v1}, 6 partitions, keyed by loan id (ADR-0021). */
public final class KafkaTopics {

    public static final String LOAN_COMMANDS = "loan.commands.v1";
    public static final String LOAN_REPLIES = "loan.replies.v1";
    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final String PAYMENT_EVENTS = "payment.events.v1";
    public static final int PARTITIONS = 6;

    private KafkaTopics() {
    }

    /** Every topic payments-service publishes to or consumes from, plus the dead-letter topics of what it consumes. */
    public static List<NewTopic> all() {
        return List.of(topic(LOAN_COMMANDS), topic(LOAN_REPLIES), topic(LOAN_EVENTS), topic(PAYMENT_EVENTS),
            dead(LOAN_REPLIES), dead(LOAN_EVENTS));
    }

    /** Dead-letter topic of a consumed topic (ADR-0024). */
    public static String deadLetter(String topic) {
        return topic + ".dlt";
    }

    private static NewTopic topic(String name) {
        return TopicBuilder.name(name).partitions(PARTITIONS).replicas(1).build();
    }

    private static NewTopic dead(String topic) {
        return TopicBuilder.name(deadLetter(topic)).partitions(1).replicas(1).build();
    }
}
