package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.config.TopicBuilder;

/** Topic names and layout (ADR-0021): {@code <context>.<kind>.v1}, 6 partitions, keyed by loan id. */
@Configuration(proxyBeanMethods = false)
public class KafkaTopics {

    public static final String LOAN_EVENTS = "loan.events.v1";
    public static final int PARTITIONS = 6;

    @Bean
    NewTopic loanEventsTopic() {
        return TopicBuilder.name(LOAN_EVENTS).partitions(PARTITIONS).build();
    }
}
