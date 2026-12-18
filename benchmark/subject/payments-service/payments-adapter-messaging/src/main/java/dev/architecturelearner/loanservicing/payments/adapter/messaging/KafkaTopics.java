package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.kafka.config.TopicBuilder;

/** Topics are {@code <context>.<kind>.v1}, 6 partitions each, keyed by loan id (ADR-0021). */
public final class KafkaTopics {

    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final String LOAN_COMMANDS = "loan.commands.v1";
    public static final String LOAN_REPLIES = "loan.replies.v1";
    public static final String PAYMENT_EVENTS = "payment.events.v1";
    public static final String DEAD_LETTER_SUFFIX = ".dlt";
    public static final int PARTITIONS = 6;

    private KafkaTopics() {}

    static NewTopic topic(String name) {
        return TopicBuilder.name(name).partitions(PARTITIONS).build();
    }

    static NewTopic deadLetterOf(String topic) {
        return TopicBuilder.name(topic + DEAD_LETTER_SUFFIX).partitions(1).build();
    }

    /** The saga's command goes to the loan; everything else payments publishes is a payment event. */
    static String topicFor(String eventType) {
        return "payments.ApplyPaymentToLoan.v1".equals(eventType) ? LOAN_COMMANDS : PAYMENT_EVENTS;
    }
}
