package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.time.Duration;
import java.time.OffsetDateTime;
import java.util.Optional;

/**
 * Table-backed idempotency keys (ADR-0015). The API is plain data: the web adapter's response type is mapped to
 * and from it in loan-bootstrap. Keys expire after 24 h and an expired key can be saved again.
 */
public final class JdbcIdempotencyStore {

    static final Duration TTL = Duration.ofHours(24);

    public record Stored(String requestHash, int responseStatus, String responseBodyJson) {}

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcIdempotencyStore(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    public Optional<Stored> find(String key) {
        return jdbc.sql("""
                SELECT request_hash, response_status, response_body::text AS body
                  FROM idempotency_keys
                 WHERE key = :key AND created_at > :cutoff
                """)
            .param("key", key)
            .param("cutoff", now().minus(TTL))
            .query((rs, n) -> new Stored(rs.getString("request_hash"), rs.getInt("response_status"),
                rs.getString("body")))
            .optional();
    }

    /** Stores the response; fails if a key that has not expired already exists, which rolls the use case back. */
    public void save(String key, Stored stored) {
        int saved = jdbc.sql("""
                INSERT INTO idempotency_keys (key, request_hash, response_status, response_body, created_at)
                VALUES (:key, :hash, :status, CAST(:body AS jsonb), :now)
                ON CONFLICT (key) DO UPDATE
                   SET request_hash = EXCLUDED.request_hash, response_status = EXCLUDED.response_status,
                       response_body = EXCLUDED.response_body, created_at = EXCLUDED.created_at
                 WHERE idempotency_keys.created_at <= :cutoff
                """)
            .param("key", key)
            .param("hash", stored.requestHash())
            .param("status", stored.responseStatus())
            .param("body", stored.responseBodyJson())
            .param("now", now())
            .param("cutoff", now().minus(TTL))
            .update();
        if (saved == 0) {
            throw new IllegalStateException("Idempotency key already in use: " + key);
        }
    }

    private OffsetDateTime now() {
        return OffsetDateTime.now(clock);
    }
}
