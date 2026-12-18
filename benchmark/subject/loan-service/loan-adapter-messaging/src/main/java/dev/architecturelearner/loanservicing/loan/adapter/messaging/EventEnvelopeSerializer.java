package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import org.springframework.stereotype.Component;

import java.time.format.DateTimeFormatter;

/**
 * Builds the CloudEvents-attribute JSON envelope of ADR-0021. The envelope {@code id} is the outbox row id, so
 * a consumer sees the same id when the relay sends a message twice and can drop the duplicate (ADR-0024).
 */
@Component
public class EventEnvelopeSerializer {

    static final String SOURCE = "/loan-service";
    static final String SCHEMA_BASE = "https://architecturelearner.dev/contracts/";

    private final ObjectMapper json;

    public EventEnvelopeSerializer(ObjectMapper json) {
        this.json = json;
    }

    public String serialize(Outbox.Message message) {
        ObjectNode envelope = json.createObjectNode();
        envelope.put("id", message.id().toString());
        envelope.put("type", message.eventType());
        envelope.put("source", SOURCE);
        envelope.put("subject", message.aggregateId().toString());
        envelope.put("time", DateTimeFormatter.ISO_INSTANT.format(message.occurredAt()));
        envelope.put("dataschema", dataSchema(message.eventType(), message.topic()));
        try {
            envelope.set("data", json.readTree(message.payload()));
            return json.writeValueAsString(envelope);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Outbox message " + message.id() + " is not valid JSON", e);
        }
    }

    /**
     * {@code loan.PaymentApplied.v1} on {@code loan.events.v1} is described by
     * {@code events/loan/PaymentApplied.v1.json}; the kind ({@code events}, {@code commands}, {@code replies})
     * is the middle part of the topic name.
     */
    static String dataSchema(String eventType, String topic) {
        int dot = eventType.indexOf('.');
        String kind = topic.split("\\.")[1];
        return SCHEMA_BASE + kind + "/" + eventType.substring(0, dot) + "/" + eventType.substring(dot + 1) + ".json";
    }
}
