package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.clients.producer.KafkaProducer;
import org.apache.kafka.clients.producer.ProducerConfig;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.apache.kafka.common.TopicPartition;
import org.apache.kafka.common.serialization.StringDeserializer;
import org.apache.kafka.common.serialization.StringSerializer;
import org.springframework.cloud.contract.verifier.converter.YamlContract;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierReceiver;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierSender;

import org.springframework.messaging.Message;
import org.springframework.messaging.support.MessageBuilder;

import java.time.Duration;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.TimeUnit;
import java.util.stream.Collectors;

/**
 * Spring Cloud Contract ships no Kafka transport, so this is ours (ADR-0025): the verifier reads what the producer
 * really sent to a topic, and the Stub Runner's trigger really produces to a topic, which the consumer's own
 * {@code @KafkaListener} then reads. The message payload is the envelope JSON, as a String.
 * <p>
 * {@link #mark} remembers where a topic ends, so that {@link #receive} sees only what was sent after it.
 */
public class KafkaContractMessaging implements MessageVerifierSender<Message<?>>, MessageVerifierReceiver<Message<?>> {

    private final String bootstrapServers;
    private final ObjectMapper json;
    private final Map<String, Map<TopicPartition, Long>> marks = new ConcurrentHashMap<>();

    public KafkaContractMessaging(String bootstrapServers, ObjectMapper json) {
        this.bootstrapServers = bootstrapServers;
        this.json = json;
    }

    /** Remembers the end of the topic now. */
    public void mark(String topic) {
        try (KafkaConsumer<String, String> consumer = consumer()) {
            List<TopicPartition> partitions = partitionsOf(consumer, topic);
            consumer.assign(partitions);
            marks.put(topic, new HashMap<>(consumer.endOffsets(partitions)));
        }
    }

    @Override
    public void send(Message<?> message, String destination, YamlContract contract) {
        send(message.getPayload(), message.getHeaders(), destination, contract);
    }

    @Override
    public <T> void send(T payload, Map<String, Object> headers, String destination, YamlContract contract) {
        try {
            produce(payload instanceof String text ? text : json.writeValueAsString(payload), destination);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Cannot serialize the stub message", e);
        }
    }

    @Override
    public Message<?> receive(String destination, long timeout, TimeUnit timeUnit, YamlContract contract) {
        Map<TopicPartition, Long> from = marks.get(destination);
        try (KafkaConsumer<String, String> consumer = consumer()) {
            List<TopicPartition> partitions = from == null ? partitionsOf(consumer, destination)
                    : List.copyOf(from.keySet());
            consumer.assign(partitions);
            if (from == null) {
                consumer.seekToBeginning(partitions);
            } else {
                from.forEach(consumer::seek);
            }
            long deadline = System.nanoTime() + timeUnit.toNanos(timeout);
            while (System.nanoTime() < deadline) {
                for (ConsumerRecord<String, String> record : consumer.poll(Duration.ofMillis(200))) {
                    return MessageBuilder.withPayload(record.value()).build();
                }
            }
            return null;
        }
    }

    @Override
    public Message<?> receive(String destination, YamlContract contract) {
        return receive(destination, 10, TimeUnit.SECONDS, contract);
    }

    private void produce(String value, String topic) {
        Map<String, Object> config = Map.of(
                ProducerConfig.BOOTSTRAP_SERVERS_CONFIG, bootstrapServers,
                ProducerConfig.KEY_SERIALIZER_CLASS_CONFIG, StringSerializer.class,
                ProducerConfig.VALUE_SERIALIZER_CLASS_CONFIG, StringSerializer.class);
        try (KafkaProducer<String, String> producer = new KafkaProducer<>(config)) {
            producer.send(new ProducerRecord<>(topic, value)).get(10, TimeUnit.SECONDS);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            throw new IllegalStateException(e);
        } catch (Exception e) {
            throw new IllegalStateException("Cannot send to " + topic, e);
        }
    }

    private KafkaConsumer<String, String> consumer() {
        return new KafkaConsumer<>(Map.of(
                ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, bootstrapServers,
                ConsumerConfig.GROUP_ID_CONFIG, "contract-" + UUID.randomUUID(),
                ConsumerConfig.ENABLE_AUTO_COMMIT_CONFIG, false,
                ConsumerConfig.KEY_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class,
                ConsumerConfig.VALUE_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class));
    }

    private static List<TopicPartition> partitionsOf(KafkaConsumer<String, String> consumer, String topic) {
        return consumer.partitionsFor(topic).stream()
                .map(info -> new TopicPartition(topic, info.partition()))
                .collect(Collectors.toList());
    }
}
