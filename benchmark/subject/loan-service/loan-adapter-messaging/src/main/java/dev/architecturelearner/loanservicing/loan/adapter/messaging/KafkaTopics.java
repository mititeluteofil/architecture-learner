package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.kafka.config.TopicBuilder;

/** Topics are {@code <context>.<kind>.v1}, 6 partitions each, keyed by loan id (ADR-0021). */
public final class KafkaTopics {

    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final String LOAN_COMMANDS = "loan.commands.v1";
    public static final String LOAN_REPLIES = "loan.replies.v1";
    public static final String DEAD_LETTER_SUFFIX = ".dlt";
    public static final int PARTITIONS = 6;

    private KafkaTopics() {}

    static NewTopic loanEvents() {
        return TopicBuilder.name(LOAN_EVENTS).partitions(PARTITIONS).build();
    }

    static NewTopic loanCommands() {
        return TopicBuilder.name(LOAN_COMMANDS).partitions(PARTITIONS).build();
    }

    static NewTopic loanReplies() {
        return TopicBuilder.name(LOAN_REPLIES).partitions(PARTITIONS).build();
    }

    static NewTopic deadLetterOf(String topic) {
        return TopicBuilder.name(topic + DEAD_LETTER_SUFFIX).partitions(1).build();
    }

    /** Replies share the outbox table with the events and are told apart by type (ADR-0020, ADR-0021). */
    static String topicFor(String eventType) {
        return switch (eventType) {
            case "loan.PaymentAppliedToLoan.v1", "loan.PaymentRejectedByLoan.v1" -> LOAN_REPLIES;
            default -> LOAN_EVENTS;
        };
    }
}
