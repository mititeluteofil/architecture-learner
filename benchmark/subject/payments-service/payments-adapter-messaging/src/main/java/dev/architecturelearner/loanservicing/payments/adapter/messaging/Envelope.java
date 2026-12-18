package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.time.Instant;
import java.util.UUID;

/** The parts of a received CloudEvents-style envelope the consumers need (ADR-0021). */
record Envelope(UUID id, String type, Instant time, JsonNode data) {

    static Envelope parse(ObjectMapper mapper, String json) {
        try {
            JsonNode root = json == null ? null : mapper.readTree(json);
            if (root == null || !root.hasNonNull("id") || !root.hasNonNull("type") || !root.hasNonNull("data")) {
                throw new MalformedMessageException("Envelope needs id, type and data", null);
            }
            Instant time = root.hasNonNull("time") ? Instant.parse(root.get("time").asText()) : Instant.now();
            return new Envelope(UUID.fromString(root.get("id").asText()), root.get("type").asText(), time,
                root.get("data"));
        } catch (JsonProcessingException | IllegalArgumentException | java.time.format.DateTimeParseException e) {
            throw new MalformedMessageException("Not a valid envelope: " + e.getMessage(), e);
        }
    }

    String text(String field) {
        if (!data.hasNonNull(field)) {
            throw new MalformedMessageException("Missing " + field + " in " + type, null);
        }
        return data.get(field).asText();
    }

    UUID uuid(String field) {
        try {
            return UUID.fromString(text(field));
        } catch (IllegalArgumentException e) {
            throw new MalformedMessageException("Not a uuid: " + field + " in " + type, e);
        }
    }

    JsonNode node(String field) {
        if (!data.hasNonNull(field)) {
            throw new MalformedMessageException("Missing " + field + " in " + type, null);
        }
        return data.get(field);
    }
}
