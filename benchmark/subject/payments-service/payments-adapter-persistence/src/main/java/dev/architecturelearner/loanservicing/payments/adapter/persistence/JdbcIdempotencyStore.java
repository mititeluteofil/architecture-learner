package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.sql.Timestamp;
import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.util.Optional;
import java.util.function.Supplier;

/**
 * The {@code idempotency_keys} table (ADR-0015). One transaction holds an advisory lock on the key, runs the action
 * (whose own transaction work joins this one) and stores the response, so the stored response and the use case's
 * writes commit or roll back together. {@code response_body} holds {@code {"location": ..., "body": ...}}, because
 * the table has no column for the Location header. Expired rows are ignored and overwritten, not deleted.
 */
public final class JdbcIdempotencyStore implements IdempotencyStore {

    private final JdbcClient jdbc;
    private final TransactionTemplate transaction;
    private final ObjectMapper mapper;
    private final Clock clock;
    private final Duration ttl;

    public JdbcIdempotencyStore(JdbcClient jdbc, TransactionTemplate transaction, ObjectMapper mapper, Clock clock,
                                Duration ttl) {
        this.jdbc = jdbc;
        this.transaction = transaction;
        this.mapper = mapper;
        this.clock = clock;
        this.ttl = ttl;
    }

    @Override
    public StoredResponse computeIfAbsent(String key, Supplier<StoredResponse> action) {
        return transaction.execute(status -> {
            jdbc.sql("SELECT pg_advisory_xact_lock(hashtextextended(:key, 0))").param("key", key).query().singleRow();
            Instant now = clock.instant();
            Optional<StoredResponse> existing = find(key, now.minus(ttl));
            if (existing.isPresent()) {
                return existing.get();
            }
            StoredResponse response = action.get();
            store(key, response, now);
            return response;
        });
    }

    private Optional<StoredResponse> find(String key, Instant notBefore) {
        return jdbc.sql("""
                SELECT request_hash, response_status, response_body::text AS response_body
                FROM idempotency_keys WHERE key = :key AND created_at > :notBefore
                """)
                .param("key", key).param("notBefore", Timestamp.from(notBefore))
                .query((rs, row) -> {
                    JsonNode envelope = read(rs.getString("response_body"));
                    JsonNode location = envelope.get("location");
                    return new StoredResponse(rs.getString("request_hash"), rs.getInt("response_status"),
                            location == null || location.isNull() ? null : location.asText(),
                            envelope.get("body").toString());
                }).optional();
    }

    private void store(String key, StoredResponse response, Instant now) {
        ObjectNode envelope = mapper.createObjectNode();
        envelope.put("location", response.location());
        envelope.set("body", read(response.body()));
        jdbc.sql("""
                INSERT INTO idempotency_keys (key, request_hash, response_status, response_body, created_at)
                VALUES (:key, :hash, :status, :body::jsonb, :now)
                ON CONFLICT (key) DO UPDATE SET request_hash = EXCLUDED.request_hash,
                    response_status = EXCLUDED.response_status, response_body = EXCLUDED.response_body,
                    created_at = EXCLUDED.created_at
                """)
                .param("key", key).param("hash", response.requestHash()).param("status", response.status())
                .param("body", envelope.toString()).param("now", Timestamp.from(now))
                .update();
    }

    private JsonNode read(String json) {
        try {
            return mapper.readTree(json);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Stored response is not JSON", e);
        }
    }
}
