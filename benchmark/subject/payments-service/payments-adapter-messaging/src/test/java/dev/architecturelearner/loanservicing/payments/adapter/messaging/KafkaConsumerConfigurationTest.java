package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.clients.consumer.Consumer;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.apache.kafka.common.PartitionInfo;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.kafka.core.KafkaOperations;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.kafka.listener.MessageListenerContainer;

import java.time.Duration;
import java.util.List;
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
    void theBackoffSettingsAreThoseOfTheAdr() {
        assertThat(KafkaConsumerConfiguration.RETRIES).isEqualTo(4);
        assertThat(KafkaConsumerConfiguration.INITIAL_INTERVAL_MS).isEqualTo(1_000L);
        assertThat(KafkaConsumerConfiguration.MULTIPLIER).isEqualTo(3.0);
        assertThat(KafkaConsumerConfiguration.MAX_INTERVAL_MS).isEqualTo(30_000L);
    }

    @Test
    void everyConsumedTopicHasADeadLetterTopicNamedAfterIt() {
        assertThat(KafkaConsumerConfiguration.deadLetterTopic(KafkaTopics.LOAN_REPLIES))
                .isEqualTo("loan.replies.v1.dlt");
        assertThat(KafkaConsumerConfiguration.deadLetterTopic(KafkaTopics.LOAN_EVENTS))
                .isEqualTo("loan.events.v1.dlt");
    }

    @SuppressWarnings("unchecked")
    private ProducerRecord<Object, Object> deadLettered(Exception failure) {
        KafkaOperations<Object, Object> kafka = mock(KafkaOperations.class);
        when(kafka.send(any(ProducerRecord.class))).thenReturn(CompletableFuture.completedFuture(null));
        DefaultErrorHandler handler = KafkaConsumerConfiguration.errorHandler(kafka);
        Consumer<?, ?> consumer = mock(Consumer.class);
        List<PartitionInfo> partitions = IntStream.range(0, 6)
                .mapToObj(i -> new PartitionInfo("loan.replies.v1.dlt", i, null, null, null)).toList();
        when(consumer.partitionsFor(eq("loan.replies.v1.dlt"), any(Duration.class))).thenReturn(partitions);
        when(consumer.partitionsFor(eq("loan.replies.v1.dlt"))).thenReturn(partitions);
        try {
            handler.handleRemaining(failure, List.of(new ConsumerRecord<>("loan.replies.v1", 4, 9L, "k", "v")),
                    consumer, mock(MessageListenerContainer.class));
        } catch (RuntimeException retried) {
            // the handler seeks back and throws, so that the container redelivers the record after the backoff
        }
        ArgumentCaptor<ProducerRecord<Object, Object>> sent = ArgumentCaptor.forClass(ProducerRecord.class);
        try {
            verify(kafka).send(sent.capture());
        } catch (AssertionError neverSent) {
            return null;
        }
        return sent.getValue();
    }

    @Test
    void aMalformedMessageOrIllegalArgumentIsDeadLetteredAtOnceOnTheSamePartition() {
        for (Exception fatal : List.of(new MalformedMessageException("bad"), new IllegalArgumentException("bad"))) {
            ProducerRecord<Object, Object> record = deadLettered(fatal);

            assertThat(record).as(fatal.getClass().getSimpleName()).isNotNull();
            assertThat(record.topic()).isEqualTo("loan.replies.v1.dlt");
            assertThat(record.partition()).isEqualTo(4);
        }
    }

    @Test
    void anythingElseIsRetriedFirst() {
        assertThat(deadLettered(new IllegalStateException("database is down"))).isNull();
    }
}
