package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.common.TopicPartition;
import org.springframework.kafka.core.KafkaOperations;
import org.springframework.kafka.listener.DeadLetterPublishingRecoverer;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.util.backoff.ExponentialBackOff;

import java.time.Duration;

/**
 * ADR-0024: exponential backoff (1 s up to 30 s, 5 attempts), then the record goes to {@code <topic>.dlt}.
 * {@code ConcurrentModification} and transient database errors are retried; a {@link MalformedCommand} is not.
 * A refused payment never gets here: it becomes a rejection reply.
 */
final class CommandErrorHandling {

    private CommandErrorHandling() {}

    static DefaultErrorHandler errorHandler(KafkaOperations<String, String> kafka, Duration initialInterval,
                                            Duration maxInterval, int attempts) {
        var recoverer = new DeadLetterPublishingRecoverer(kafka,
                (record, failure) -> new TopicPartition(record.topic() + KafkaTopics.DEAD_LETTER_SUFFIX, -1));
        ExponentialBackOff backOff = new ExponentialBackOff(initialInterval.toMillis(), 2.0);
        backOff.setMaxInterval(maxInterval.toMillis());
        backOff.setMaxAttempts(attempts - 1); // retries after the first delivery
        DefaultErrorHandler handler = new DefaultErrorHandler(recoverer, backOff);
        handler.addNotRetryableExceptions(MalformedCommand.class);
        return handler;
    }
}
