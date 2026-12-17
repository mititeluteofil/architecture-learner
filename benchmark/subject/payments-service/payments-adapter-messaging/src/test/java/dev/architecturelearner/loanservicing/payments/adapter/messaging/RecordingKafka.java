package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.clients.producer.Callback;
import org.apache.kafka.clients.producer.Producer;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.apache.kafka.clients.producer.RecordMetadata;
import org.apache.kafka.common.TopicPartition;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.core.ProducerFactory;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CompletableFuture;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.when;

/** A Kafka producer that only records what the real relay sends; contract tests read the records back. */
final class RecordingKafka {

    final List<ProducerRecord<String, String>> sent = new ArrayList<>();
    final KafkaTemplate<String, String> template;

    @SuppressWarnings("unchecked")
    RecordingKafka() {
        Producer<String, String> producer = mock(Producer.class);
        when(producer.send(any(ProducerRecord.class), any(Callback.class))).thenAnswer(invocation -> {
            ProducerRecord<String, String> record = invocation.getArgument(0);
            sent.add(record);
            var metadata = new RecordMetadata(new TopicPartition(record.topic(), 0), 0, 0, 0, 0, 0);
            ((Callback) invocation.getArgument(1)).onCompletion(metadata, null);
            return CompletableFuture.completedFuture(metadata);
        });
        template = new KafkaTemplate<>(new ProducerFactory<String, String>() {
            @Override
            public Producer<String, String> createProducer() {
                return producer;
            }
        });
    }
}
