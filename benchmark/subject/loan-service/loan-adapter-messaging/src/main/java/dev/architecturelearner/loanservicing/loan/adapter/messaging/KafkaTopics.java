package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.kafka.config.TopicBuilder;

import java.util.List;

/** Topics are {@code <context>.<kind>.v1}, 6 partitions, keyed by loan id (ADR-0021). */
public final class KafkaTopics {

    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final String LOAN_COMMANDS = "loan.commands.v1";
    public static final String LOAN_REPLIES = "loan.replies.v1";
    public static final int PARTITIONS = 6;

    private KafkaTopics() {
    }

    public static NewTopic loanEvents() {
        return topic(LOAN_EVENTS);
    }

    /** Every topic loan-service publishes to or consumes from, plus the dead-letter topic of what it consumes. */
    public static List<NewTopic> all() {
        return List.of(topic(LOAN_EVENTS), topic(LOAN_COMMANDS), topic(LOAN_REPLIES),
            TopicBuilder.name(deadLetter(LOAN_COMMANDS)).partitions(1).replicas(1).build());
    }

    /** Dead-letter topic of a consumed topic (ADR-0024). */
    public static String deadLetter(String topic) {
        return topic + ".dlt";
    }

    /** The two replies to a payment command go to {@code loan.replies.v1}; everything else is an event. */
    public static String topicFor(String eventType) {
        return LoanReplies.isReply(eventType) ? LOAN_REPLIES : LOAN_EVENTS;
    }

    private static NewTopic topic(String name) {
        return TopicBuilder.name(name).partitions(PARTITIONS).replicas(1).build();
    }
}
