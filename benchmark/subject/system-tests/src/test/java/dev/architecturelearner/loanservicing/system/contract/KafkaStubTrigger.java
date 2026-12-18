package dev.architecturelearner.loanservicing.system.contract;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.springframework.cloud.contract.verifier.converter.YamlContract;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierReceiver;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierSender;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.messaging.Message;

import java.nio.charset.StandardCharsets;
import java.util.Map;
import java.util.concurrent.TimeUnit;

/**
 * Stub Runner has no Kafka transport of its own: it hands the message of a triggered contract to whatever
 * {@link MessageVerifierSender} bean the test context has (typed with Spring's {@link Message}, like the transports
 * Stub Runner ships for other brokers, so its own auto-configurations stay satisfied). This one writes it to the contract's {@code sentTo} topic
 * on a real broker, keyed like the real producers key their records (by the envelope's subject, the loan id), so the
 * consumer under test receives exactly what the stub says the producer sends.
 */
final class KafkaStubTrigger implements MessageVerifierSender<Message<?>>, MessageVerifierReceiver<Message<?>> {

    private final KafkaTemplate<String, String> kafka;
    private final ObjectMapper mapper;

    KafkaStubTrigger(KafkaTemplate<String, String> kafka, ObjectMapper mapper) {
        this.kafka = kafka;
        this.mapper = mapper;
    }

    @Override
    public <T> void send(T payload, Map<String, Object> headers, String destination, YamlContract contract) {
        try {
            String json = payload instanceof String text ? text
                : payload instanceof byte[] bytes ? new String(bytes, StandardCharsets.UTF_8)
                : mapper.writeValueAsString(payload);
            JsonNode envelope = mapper.readTree(json);
            String key = envelope.hasNonNull("subject") ? envelope.get("subject").asText() : null;
            var record = new ProducerRecord<>(destination, key, json);
            headers.forEach((name, value) -> record.headers().add(name, String.valueOf(value).getBytes(StandardCharsets.UTF_8)));
            kafka.send(record).get(10, TimeUnit.SECONDS);
        } catch (Exception e) {
            throw new IllegalStateException("Could not send the stub message to " + destination, e);
        }
    }

    @Override
    public void send(Message<?> message, String destination, YamlContract contract) {
        send(message.getPayload(), message.getHeaders(), destination, contract);
    }

    @Override
    public Message<?> receive(String destination, long timeout, TimeUnit timeUnit, YamlContract contract) {
        throw new UnsupportedOperationException("consumer tests only trigger stubs");
    }

    @Override
    public Message<?> receive(String destination, YamlContract contract) {
        throw new UnsupportedOperationException("consumer tests only trigger stubs");
    }
}
