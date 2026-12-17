package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import org.apache.kafka.common.TopicPartition;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaOperations;
import org.springframework.kafka.listener.CommonErrorHandler;
import org.springframework.kafka.listener.DeadLetterPublishingRecoverer;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.kafka.support.ExponentialBackOffWithMaxRetries;

/**
 * ADR-0024: a failing record is retried with exponential backoff (1 s, 3 s, 9 s, 27 s: five attempts in all),
 * then published to {@code <topic>.dlt} on the same partition and skipped. A malformed message and an illegal
 * argument cannot succeed later, so they skip the retries. Spring Boot hands this bean to the listener factory.
 */
@Configuration(proxyBeanMethods = false)
public class KafkaConsumerConfiguration {

    static final int RETRIES = 4;
    static final long INITIAL_INTERVAL_MS = 1_000;
    static final double MULTIPLIER = 3.0;
    static final long MAX_INTERVAL_MS = 30_000;

    @Bean
    CommonErrorHandler kafkaErrorHandler(KafkaOperations<?, ?> kafka) {
        return errorHandler(kafka);
    }

    static DefaultErrorHandler errorHandler(KafkaOperations<?, ?> kafka) {
        DeadLetterPublishingRecoverer recoverer = new DeadLetterPublishingRecoverer(kafka,
                (record, error) -> new TopicPartition(deadLetterTopic(record.topic()), record.partition()));
        ExponentialBackOffWithMaxRetries backOff = new ExponentialBackOffWithMaxRetries(RETRIES);
        backOff.setInitialInterval(INITIAL_INTERVAL_MS);
        backOff.setMultiplier(MULTIPLIER);
        backOff.setMaxInterval(MAX_INTERVAL_MS);
        DefaultErrorHandler handler = new DefaultErrorHandler(recoverer, backOff);
        // ConcurrentModification and transient database errors stay retryable (the default for everything else).
        handler.addNotRetryableExceptions(MalformedMessageException.class, IllegalArgumentException.class,
                DomainException.class);
        return handler;
    }

    static String deadLetterTopic(String topic) {
        return topic + KafkaTopics.DEAD_LETTER_SUFFIX;
    }
}
