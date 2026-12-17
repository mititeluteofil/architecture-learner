package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Instant;
import java.util.List;
import java.util.UUID;

/**
 * The outbox (ADR-0020). Unlike loan-service's, each row holds the whole envelope and its topic and key, because
 * payments-service publishes to two topics and a resent command must keep its envelope id.
 */
public final class JdbcOutbox {

    private static final Logger log = LoggerFactory.getLogger(JdbcOutbox.class);

    public record OutboxRow(UUID id, String topic, String messageKey, String eventType, String envelope,
                            String headers, Instant occurredAt, int attempts) {}

    @FunctionalInterface
    public interface RowHandler {
        void handle(OutboxRow row) throws Exception;
    }

    private final JdbcClient jdbc;
    private final TransactionTemplate transaction;

    public JdbcOutbox(JdbcClient jdbc, TransactionTemplate transaction) {
        this.jdbc = jdbc;
        this.transaction = transaction;
    }

    /** Inserts one row in the caller's transaction. */
    public void append(UUID id, String topic, String messageKey, String eventType, String envelopeJson,
                       String headersJson, Instant occurredAt) {
        jdbc.sql("""
                INSERT INTO outbox (id, topic, message_key, event_type, payload, headers, occurred_at)
                VALUES (:id, :topic, :key, :eventType, CAST(:payload AS jsonb), CAST(:headers AS jsonb), :occurredAt)
                """)
            .param("id", id)
            .param("topic", topic)
            .param("key", messageKey)
            .param("eventType", eventType)
            .param("payload", envelopeJson)
            .param("headers", headersJson)
            .param("occurredAt", Rows.timestamp(occurredAt))
            .update();
    }

    /**
     * In one transaction: locks up to {@code limit} unpublished rows (skipping rows other relays hold), oldest
     * first, and hands each to the handler. A row is marked published once the handler returns; if the handler
     * throws, that row's attempts is incremented and the batch stops. Returns the rows published.
     */
    public int relayBatch(int limit, RowHandler handler) {
        Integer published = transaction.execute(status -> {
            List<OutboxRow> rows = jdbc.sql("""
                    SELECT id, topic, message_key, event_type, payload::text AS payload, headers::text AS headers,
                           occurred_at, attempts
                      FROM outbox
                     WHERE published_at IS NULL
                     ORDER BY occurred_at
                     LIMIT :limit
                       FOR UPDATE SKIP LOCKED
                    """)
                .param("limit", limit)
                .query((rs, n) -> new OutboxRow(rs.getObject("id", UUID.class), rs.getString("topic"),
                    rs.getString("message_key"), rs.getString("event_type"), rs.getString("payload"),
                    rs.getString("headers"), Rows.instant(rs, "occurred_at"), rs.getInt("attempts")))
                .list();
            int done = 0;
            for (OutboxRow row : rows) {
                try {
                    handler.handle(row);
                } catch (Exception e) {
                    log.warn("Relaying outbox row {} failed (attempt {}): {}", row.id(), row.attempts() + 1,
                        e.toString());
                    jdbc.sql("UPDATE outbox SET attempts = attempts + 1 WHERE id = :id")
                        .param("id", row.id()).update();
                    break;
                }
                jdbc.sql("UPDATE outbox SET published_at = now() WHERE id = :id").param("id", row.id()).update();
                done++;
            }
            return done;
        });
        return published == null ? 0 : published;
    }

    /** Deletes rows published before the cutoff; unpublished rows are never touched. */
    public int deletePublishedBefore(Instant cutoff) {
        return jdbc.sql("DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < :cutoff")
            .param("cutoff", Rows.timestamp(cutoff)).update();
    }
}
