package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Component;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.Objects;
import java.util.Optional;
import java.util.function.Supplier;

/**
 * {@code idempotency_keys} table (ADR-0015). Checking the key, running the use case and storing the response are
 * one transaction, so a crash cannot leave a key without its effect or the effect without its key. An advisory
 * lock on the key makes a concurrent call with the same key wait until the first one commits, and then replay.
 * If the first one fails nothing is stored and the waiting call runs the request itself.
 */
@Component
public class JdbcIdempotencyStore implements IdempotencyStore {

    private record Stored(Entry entry, Instant createdAt) {
    }

    private final JdbcClient jdbc;
    private final TransactionTemplate transaction;
    private final Clock clock;

    public JdbcIdempotencyStore(JdbcClient jdbc, PlatformTransactionManager transactionManager, Clock clock) {
        this.jdbc = jdbc;
        this.transaction = new TransactionTemplate(transactionManager);
        this.clock = Objects.requireNonNull(clock, "clock");
    }

    @Override
    public Entry getOrStore(String key, String requestHash, Supplier<Response> firstRequest) {
        Objects.requireNonNull(key, "key");
        Objects.requireNonNull(requestHash, "requestHash");
        Objects.requireNonNull(firstRequest, "firstRequest");
        return transaction.execute(status -> {
            // Held until commit or rollback; hashtextextended keeps the key's text out of the lock space.
            jdbc.sql("SELECT pg_advisory_xact_lock(hashtextextended(:key, 0))")
                    .param("key", key)
                    .query((rs, n) -> n)
                    .list();
            Instant now = clock.instant();
            Optional<Stored> existing = find(key);
            if (existing.isPresent()) {
                if (existing.get().createdAt().plus(RETENTION).isAfter(now)) {
                    return existing.get().entry();
                }
                jdbc.sql("DELETE FROM idempotency_keys WHERE key = :key").param("key", key).update();
            }
            Response response = firstRequest.get();
            jdbc.sql("""
                            INSERT INTO idempotency_keys (key, request_hash, response_status, response_body, created_at)
                            VALUES (:key, :hash, :status, CAST(:body AS jsonb), :createdAt)
                            """)
                    .param("key", key)
                    .param("hash", requestHash)
                    .param("status", response.status())
                    .param("body", response.body())
                    .param("createdAt", OffsetDateTime.ofInstant(now, ZoneOffset.UTC))
                    .update();
            return new Entry(requestHash, response);
        });
    }

    private Optional<Stored> find(String key) {
        return jdbc.sql("""
                        SELECT request_hash, response_status, CAST(response_body AS text) AS response_body, created_at
                          FROM idempotency_keys WHERE key = :key
                        """)
                .param("key", key)
                .query((rs, n) -> new Stored(
                        new Entry(rs.getString("request_hash"),
                                new Response(rs.getInt("response_status"), rs.getString("response_body"))),
                        rs.getObject("created_at", OffsetDateTime.class).toInstant()))
                .optional();
    }
}
