package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.sql.Timestamp;
import java.time.Instant;
import java.util.List;
import java.util.UUID;

/** The relay's side of the outbox (ADR-0020): lock a batch, report outcomes, commit. */
public final class JdbcOutboxStore implements OutboxStore {

    private final JdbcClient jdbc;
    private final TransactionTemplate transaction;

    public JdbcOutboxStore(JdbcClient jdbc, TransactionTemplate transaction) {
        this.jdbc = jdbc;
        this.transaction = transaction;
    }

    @Override
    public void relayBatch(int limit, BatchHandler handler) {
        transaction.executeWithoutResult(status -> {
            List<OutboxMessage> messages = lock(limit);
            if (!messages.isEmpty()) {
                handler.handle(messages, new Outcomes() {
                    @Override
                    public void published(UUID messageId) {
                        jdbc.sql("UPDATE outbox SET published_at = now() WHERE id = :id")
                                .param("id", messageId).update();
                    }

                    @Override
                    public void failed(UUID messageId) {
                        jdbc.sql("UPDATE outbox SET attempts = attempts + 1 WHERE id = :id")
                                .param("id", messageId).update();
                    }
                });
            }
        });
    }

    /**
     * {@code SKIP LOCKED} lets replicas take different rows, but a second relay could then send a loan's later
     * event while the first still holds its earlier one. So rows are dropped when an earlier unpublished row of
     * the same loan is outside this batch (held by someone else, or beyond the limit).
     */
    private List<OutboxMessage> lock(int limit) {
        List<OutboxMessage> batch = jdbc.sql("""
                SELECT id, aggregate_type, aggregate_id, event_type, payload::text AS payload, occurred_at, attempts
                FROM outbox WHERE published_at IS NULL
                ORDER BY occurred_at LIMIT :limit FOR UPDATE SKIP LOCKED
                """)
                .param("limit", limit)
                .query((rs, row) -> new OutboxMessage(rs.getObject("id", UUID.class),
                        rs.getString("aggregate_type"), rs.getObject("aggregate_id", UUID.class),
                        rs.getString("event_type"), rs.getString("payload"),
                        rs.getTimestamp("occurred_at").toInstant(), rs.getInt("attempts")))
                .list();
        if (batch.isEmpty()) {
            return batch;
        }
        List<UUID> ids = batch.stream().map(OutboxMessage::id).toList();
        List<UUID> blocked = jdbc.sql("""
                SELECT o.id FROM outbox o WHERE o.id IN (:ids) AND EXISTS (
                    SELECT 1 FROM outbox e
                    WHERE e.aggregate_id = o.aggregate_id AND e.published_at IS NULL
                      AND e.occurred_at < o.occurred_at AND e.id NOT IN (:ids))
                """)
                .param("ids", ids)
                .query((rs, row) -> rs.getObject("id", UUID.class)).list();
        return batch.stream().filter(m -> !blocked.contains(m.id())).toList();
    }

    @Override
    public int deletePublishedBefore(Instant cutoff) {
        return jdbc.sql("DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < :cutoff")
                .param("cutoff", Timestamp.from(cutoff)).update();
    }
}
