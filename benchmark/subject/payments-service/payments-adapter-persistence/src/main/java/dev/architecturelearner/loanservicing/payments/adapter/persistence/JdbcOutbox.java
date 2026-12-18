package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Component;

import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;

/**
 * The relay's view of the {@code outbox} table (ADR-0020). It holds the SQL because only this adapter may use
 * Spring JDBC; the messaging adapter reaches it through a bridge in bootstrap. {@link #lockBatch} and the
 * methods that follow it belong to one transaction, which keeps the row locks until commit.
 */
@Component
public class JdbcOutbox {

    /** An outbox row, with {@code payload} and {@code headers} as JSON text. */
    public record Row(UUID id, String aggregateType, UUID aggregateId, String eventType, String payload,
                      String headers, Instant occurredAt, String topic,
                      String key) {
    }

    private static final String LOCK_BATCH = """
            SELECT id, aggregate_type, aggregate_id, event_type, CAST(payload AS text) AS payload,
                   CAST(headers AS text) AS headers, occurred_at, topic, message_key
              FROM outbox
             WHERE published_at IS NULL
             ORDER BY occurred_at, id
             LIMIT :limit
               FOR UPDATE SKIP LOCKED
            """;

    private static final String UNPUBLISHED_OF = """
            SELECT aggregate_id, id
              FROM outbox
             WHERE published_at IS NULL AND aggregate_id IN (:aggregateIds)
             ORDER BY aggregate_id, occurred_at, id
            """;

    private final JdbcClient jdbc;

    public JdbcOutbox(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    /**
     * Locks up to {@code limit} unpublished rows, oldest first, skipping rows another relay holds. A row is only
     * returned if every older unpublished row of its aggregate is returned too: otherwise another replica may
     * still be sending that older event, and sending this one now would reorder the loan's events.
     */
    public List<Row> lockBatch(int limit) {
        Transactions.requireActive("Locking outbox rows");
        List<Row> candidates = jdbc.sql(LOCK_BATCH)
                .param("limit", limit)
                .query((rs, n) -> new Row(
                        rs.getObject("id", UUID.class),
                        rs.getString("aggregate_type"),
                        rs.getObject("aggregate_id", UUID.class),
                        rs.getString("event_type"),
                        rs.getString("payload"),
                        rs.getString("headers"),
                        rs.getObject("occurred_at", OffsetDateTime.class).toInstant(),
                        rs.getString("topic"),
                        rs.getString("message_key")))
                .list();
        if (candidates.isEmpty()) {
            return candidates;
        }
        Set<UUID> locked = new HashSet<>();
        Set<UUID> aggregates = new HashSet<>();
        for (Row row : candidates) {
            locked.add(row.id());
            aggregates.add(row.aggregateId());
        }
        Map<UUID, List<UUID>> unpublished = new LinkedHashMap<>();
        jdbc.sql(UNPUBLISHED_OF)
                .param("aggregateIds", List.copyOf(aggregates))
                .query((rs, n) -> {
                    unpublished.computeIfAbsent(rs.getObject("aggregate_id", UUID.class), k -> new ArrayList<>())
                            .add(rs.getObject("id", UUID.class));
                    return null;
                })
                .list();
        Set<UUID> sendable = new HashSet<>();
        for (List<UUID> ids : unpublished.values()) {
            for (UUID id : ids) {
                if (!locked.contains(id)) {
                    break;
                }
                sendable.add(id);
            }
        }
        return candidates.stream().filter(row -> sendable.contains(row.id())).toList();
    }

    public void markPublished(UUID id) {
        jdbc.sql("UPDATE outbox SET published_at = now() WHERE id = :id").param("id", id).update();
    }

    public void recordFailure(UUID id) {
        jdbc.sql("UPDATE outbox SET attempts = attempts + 1 WHERE id = :id").param("id", id).update();
    }

    /** Deletes published rows older than {@code cutoff}; unpublished rows are never deleted. */
    public int deletePublishedBefore(Instant cutoff) {
        return jdbc.sql("DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < :cutoff")
                .param("cutoff", OffsetDateTime.ofInstant(cutoff, ZoneOffset.UTC))
                .update();
    }
}
