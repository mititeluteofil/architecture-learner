package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.common.TopicPartition;
import org.springframework.kafka.core.KafkaOperations;
import org.springframework.kafka.listener.DeadLetterPublishingRecoverer;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.kafka.support.ExponentialBackOffWithMaxRetries;

/** Retries with exponential backoff (1 s up to 30 s, 5 retries), then publishes to {@code <topic>.dlt} (ADR-0024). */
public final class KafkaErrorHandling {

    static final int MAX_RETRIES = 5;
    static final long INITIAL_INTERVAL_MS = 1_000;
    static final long MAX_INTERVAL_MS = 30_000;
    static final double MULTIPLIER = 2.0;

    private KafkaErrorHandling() {
    }

    public static DefaultErrorHandler errorHandler(KafkaOperations<?, ?> kafka) {
        var recoverer = new DeadLetterPublishingRecoverer(kafka,
            (record, exception) -> new TopicPartition(KafkaTopics.deadLetter(record.topic()), -1));
        var handler = new DefaultErrorHandler(recoverer, backOff());
        handler.addNotRetryableExceptions(MalformedMessageException.class);
        return handler;
    }

    static ExponentialBackOffWithMaxRetries backOff() {
        var backOff = new ExponentialBackOffWithMaxRetries(MAX_RETRIES);
        backOff.setInitialInterval(INITIAL_INTERVAL_MS);
        backOff.setMultiplier(MULTIPLIER);
        backOff.setMaxInterval(MAX_INTERVAL_MS);
        return backOff;
    }
}
