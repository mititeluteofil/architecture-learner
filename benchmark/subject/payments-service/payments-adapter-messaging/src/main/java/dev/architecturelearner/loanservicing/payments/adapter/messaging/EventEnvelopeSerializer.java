package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore.OutboxMessage;

/**
 * Builds the CloudEvents-attribute JSON envelope (ADR-0021) from an outbox row. The envelope {@code id} is the row id,
 * so a redelivery after a crash carries the same {@code id}. A resend of a saga command is a new row, hence a new
 * envelope id, but it repeats the {@code commandId} in {@code data}, which is what the loan's inbox dedupes on.
 */
public final class EventEnvelopeSerializer {

    static final String SOURCE = "/payments-service";
    static final String SCHEMA_BASE = "https://schemas.loan-servicing.example/events/payments/";

    private final ObjectMapper mapper;

    public EventEnvelopeSerializer(ObjectMapper mapper) {
        this.mapper = mapper;
    }

    public String serialize(OutboxMessage message) {
        try {
            ObjectNode envelope = mapper.createObjectNode();
            envelope.put("id", message.id().toString());
            envelope.put("type", message.eventType());
            envelope.put("source", SOURCE);
            envelope.put("subject", message.aggregateId().toString());
            envelope.put("time", message.occurredAt().toString());
            envelope.put("dataschema", SCHEMA_BASE + schemaFile(message.eventType()));
            envelope.set("data", mapper.readTree(message.payload()));
            return mapper.writeValueAsString(envelope);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Outbox row " + message.id() + " has an unreadable payload", e);
        }
    }

    /** {@code payments.PaymentCompleted.v1} is described by {@code PaymentCompleted.v1.json}. */
    static String schemaFile(String eventType) {
        int dot = eventType.indexOf('.');
        return eventType.substring(dot + 1) + ".json";
    }
}
