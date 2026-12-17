package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import org.springframework.stereotype.Component;

import java.time.format.DateTimeFormatter;

/**
 * Builds the CloudEvents-attribute JSON envelope of ADR-0021. The envelope {@code id} is the outbox row id, so a
 * consumer sees the same id when the relay sends a message twice. A saga resend is a new outbox row with a new
 * envelope id but the same {@code commandId} in {@code data}, which is what loan-service dedupes on.
 */
@Component
public class EnvelopeSerializer {

    static final String SOURCE = "/payments-service";
    static final String SCHEMA_BASE = "https://architecturelearner.dev/contracts/";

    private final ObjectMapper json;

    public EnvelopeSerializer(ObjectMapper json) {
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
     * {@code loan.ApplyPaymentToLoan.v1} on {@code loan.commands.v1} is described by
     * {@code commands/loan/ApplyPaymentToLoan.v1.json}; the kind is the middle part of the topic name.
     */
    static String dataSchema(String eventType, String topic) {
        int dot = eventType.indexOf('.');
        String kind = topic.split("\\.")[1];
        return SCHEMA_BASE + kind + "/" + eventType.substring(0, dot) + "/" + eventType.substring(dot + 1) + ".json";
    }
}
