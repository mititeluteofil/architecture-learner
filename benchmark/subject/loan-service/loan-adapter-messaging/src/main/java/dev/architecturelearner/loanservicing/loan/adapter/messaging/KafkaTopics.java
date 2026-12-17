package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.kafka.config.TopicBuilder;

/** Topics are {@code <context>.<kind>.v1}, 6 partitions, keyed by loan id (ADR-0021). */
public final class KafkaTopics {

    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final int PARTITIONS = 6;

    private KafkaTopics() {
    }

    public static NewTopic loanEvents() {
        return TopicBuilder.name(LOAN_EVENTS).partitions(PARTITIONS).replicas(1).build();
    }
}
