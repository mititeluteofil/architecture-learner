package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.util.UUID;

/** The parts of a received CloudEvents-style envelope the consumers need (ADR-0021). */
record Envelope(UUID id, String type, JsonNode data) {

    static Envelope parse(ObjectMapper mapper, String json) {
        try {
            JsonNode root = json == null ? null : mapper.readTree(json);
            if (root == null || !root.hasNonNull("id") || !root.hasNonNull("type") || !root.hasNonNull("data")) {
                throw new MalformedMessageException("Envelope needs id, type and data", null);
            }
            return new Envelope(UUID.fromString(root.get("id").asText()), root.get("type").asText(), root.get("data"));
        } catch (JsonProcessingException | IllegalArgumentException e) {
            throw new MalformedMessageException("Not a valid envelope: " + e.getMessage(), e);
        }
    }
}
