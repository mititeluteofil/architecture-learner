package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.List;
import java.util.UUID;

/** Reads the outbox for the relay (ADR-0020). Rows are never deleted in-line; see {@link #deletePublishedBefore}. */
public final class JdbcOutboxStore {

    private static final Logger log = LoggerFactory.getLogger(JdbcOutboxStore.class);

    public record OutboxRow(UUID id, String aggregateType, UUID aggregateId, String eventType, String payload,
                            String headers, Instant occurredAt, int attempts) {}

    @FunctionalInterface
    public interface RowHandler {
        void handle(OutboxRow row) throws Exception;
    }

    private final JdbcClient jdbc;
    private final TransactionTemplate transaction;

    public JdbcOutboxStore(JdbcClient jdbc, TransactionTemplate transaction) {
        this.jdbc = jdbc;
        this.transaction = transaction;
    }

    /**
     * In one transaction: locks up to {@code limit} unpublished rows (skipping rows other relays hold), oldest
     * first, and hands each to the handler. A row is marked published once the handler returns; if the handler
     * throws, that row's {@code attempts} is incremented and the batch stops. Returns the rows published.
     */
    public int relayBatch(int limit, RowHandler handler) {
        Integer published = transaction.execute(status -> {
            List<OutboxRow> rows = jdbc.sql("""
                    SELECT id, aggregate_type, aggregate_id, event_type, payload::text AS payload,
                           headers::text AS headers, occurred_at, attempts
                      FROM outbox
                     WHERE published_at IS NULL
                     ORDER BY occurred_at
                     LIMIT :limit
                       FOR UPDATE SKIP LOCKED
                    """)
                .param("limit", limit)
                .query((rs, n) -> new OutboxRow(rs.getObject("id", UUID.class), rs.getString("aggregate_type"),
                    rs.getObject("aggregate_id", UUID.class), rs.getString("event_type"), rs.getString("payload"),
                    rs.getString("headers"), rs.getObject("occurred_at", OffsetDateTime.class).toInstant(),
                    rs.getInt("attempts")))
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

    /**
     * Inserts one row in the caller's transaction. Used for messages that are not domain events (the replies to
     * commands), so they are as reliable as events are (ADR-0020).
     */
    public void append(UUID id, String aggregateType, UUID aggregateId, String eventType, String payloadJson,
                       String headersJson, Instant occurredAt) {
        jdbc.sql("""
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                VALUES (:id, :type, :aggregate, :eventType, CAST(:payload AS jsonb), CAST(:headers AS jsonb),
                        :occurredAt)
                """)
            .param("id", id)
            .param("type", aggregateType)
            .param("aggregate", aggregateId)
            .param("eventType", eventType)
            .param("payload", payloadJson)
            .param("headers", headersJson)
            .param("occurredAt", OffsetDateTime.ofInstant(occurredAt, ZoneOffset.UTC))
            .update();
    }

    /** Deletes rows published before the cutoff; unpublished rows are never touched. */
    public int deletePublishedBefore(Instant cutoff) {
        return jdbc.sql("DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < :cutoff")
            .param("cutoff", OffsetDateTime.ofInstant(cutoff, ZoneOffset.UTC))
            .update();
    }
}
