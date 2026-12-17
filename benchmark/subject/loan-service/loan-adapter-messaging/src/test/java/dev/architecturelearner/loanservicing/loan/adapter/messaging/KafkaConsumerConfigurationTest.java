package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import org.apache.kafka.clients.consumer.Consumer;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.apache.kafka.common.PartitionInfo;
import org.junit.jupiter.api.Test;
import org.springframework.kafka.listener.MessageListenerContainer;
import org.springframework.kafka.core.KafkaOperations;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.kafka.support.ExponentialBackOffWithMaxRetries;
import org.springframework.util.backoff.BackOffExecution;

import java.time.Duration;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.stream.IntStream;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.ArgumentMatchers.eq;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;

/** ADR-0024: exponential backoff from 1 s, capped at 30 s, four retries, then {@code <topic>.dlt}. */
class KafkaConsumerConfigurationTest {

    @Test
    void thereAreFourRetriesAfterTheFirstAttemptWithTheDocumentedIntervals() {
        ExponentialBackOffWithMaxRetries backOff = new ExponentialBackOffWithMaxRetries(
                KafkaConsumerConfiguration.RETRIES);
        backOff.setInitialInterval(KafkaConsumerConfiguration.INITIAL_INTERVAL_MS);
        backOff.setMultiplier(KafkaConsumerConfiguration.MULTIPLIER);
        backOff.setMaxInterval(KafkaConsumerConfiguration.MAX_INTERVAL_MS);
        BackOffExecution execution = backOff.start();
        List<Long> intervals = new ArrayList<>();
        for (long next = execution.nextBackOff(); next != BackOffExecution.STOP; next = execution.nextBackOff()) {
            intervals.add(next);
        }

        assertThat(intervals).containsExactly(1_000L, 3_000L, 9_000L, 27_000L);
        assertThat(KafkaConsumerConfiguration.MAX_INTERVAL_MS).isEqualTo(30_000L);
    }

    @Test
    void theDeadLetterTopicIsTheTopicNamePlusDlt() {
        assertThat(KafkaConsumerConfiguration.deadLetterTopic(KafkaTopics.LOAN_COMMANDS))
                .isEqualTo("loan.commands.v1.dlt")
                .isEqualTo(KafkaTopics.LOAN_COMMANDS_DLT);
    }

    @SuppressWarnings("unchecked")
    private static KafkaOperations<Object, Object> mockKafka() {
        KafkaOperations<Object, Object> kafka = mock(KafkaOperations.class);
        when(kafka.send(any(ProducerRecord.class))).thenReturn(CompletableFuture.completedFuture(null));
        return kafka;
    }

    /** What the container does with a failed record: either it is dead-lettered at once, or it is retried (seek). */
    private ProducerRecord<Object, Object> deadLettered(Exception failure) {
        // A handler remembers failures per record, so each case gets a fresh one.
        KafkaOperations<Object, Object> kafka = mockKafka();
        DefaultErrorHandler errorHandler = KafkaConsumerConfiguration.errorHandler(kafka);
        var record = new ConsumerRecord<>("loan.commands.v1", 3, 7L, "key", "value");
        Consumer<?, ?> consumer = mock(Consumer.class);
        // The recoverer keeps the partition only when the dead-letter topic has it (the topic has six, like its source).
        List<PartitionInfo> partitions = IntStream.range(0, 6)
                .mapToObj(i -> new PartitionInfo("loan.commands.v1.dlt", i, null, null, null)).toList();
        when(consumer.partitionsFor(eq("loan.commands.v1.dlt"), any(Duration.class))).thenReturn(partitions);
        when(consumer.partitionsFor(eq("loan.commands.v1.dlt"))).thenReturn(partitions);
        try {
            errorHandler.handleRemaining(failure, List.of(record), consumer, mock(MessageListenerContainer.class));
        } catch (RuntimeException expectedWhenTheRecordIsRetried) {
            // the handler seeks back and throws, so that the container redelivers the record after the backoff
        }
        var sent = org.mockito.ArgumentCaptor.forClass(ProducerRecord.class);
        try {
            verify(kafka).send(sent.capture());
        } catch (AssertionError neverSent) {
            return null;
        }
        @SuppressWarnings("unchecked")
        ProducerRecord<Object, Object> result = sent.getValue();
        return result;
    }

    @Test
    void whatCannotSucceedLaterIsDeadLetteredAtOnceOnTheSamePartition() {
        for (Exception fatal : List.of(new MalformedMessageException("bad"), new IllegalArgumentException("bad"),
                new LoanNotFound(UUID.randomUUID()))) {
            ProducerRecord<Object, Object> record = deadLettered(fatal);

            assertThat(record).as(fatal.getClass().getSimpleName()).isNotNull();
            assertThat(record.topic()).isEqualTo("loan.commands.v1.dlt");
            assertThat(record.partition()).isEqualTo(3);
        }
    }

    @Test
    void anythingElseIsRetriedBeforeItIsDeadLettered() {
        assertThat(deadLettered(new IllegalStateException("database is down"))).isNull();
    }
}
