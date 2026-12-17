package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.time.Instant;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.UUID;

/** Behaves like the JDBC outbox store (same {@link OutboxSource} contract) so the relay can be tested alone. */
final class InMemoryOutbox implements OutboxSource {

    static final class Row {
        final OutboxMessage message;
        Instant publishedAt;
        int attempts;

        Row(OutboxMessage message) {
            this.message = message;
        }
    }

    final List<Row> rows = new ArrayList<>();
    /** Simulates the process dying after the broker acked but before the row was marked published. */
    boolean crashBeforeMark;
    int handlerCalls;

    Row add(UUID aggregateId, String eventType, String payload, Instant occurredAt) {
        Row row = new Row(new OutboxMessage(UUID.randomUUID(), "Loan", aggregateId, eventType, payload, "{}",
            occurredAt, 0));
        rows.add(row);
        return row;
    }

    @Override
    public synchronized int relayBatch(int limit, Handler handler) {
        List<Row> batch = rows.stream().filter(r -> r.publishedAt == null)
            .sorted(Comparator.comparing(r -> r.message.occurredAt())).limit(limit).toList();
        int published = 0;
        for (Row row : batch) {
            handlerCalls++;
            try {
                handler.handle(row.message);
            } catch (Exception e) {
                row.attempts++;
                break;
            }
            if (crashBeforeMark) {
                throw new IllegalStateException("process crashed before marking " + row.message.id());
            }
            row.publishedAt = Instant.now();
            published++;
        }
        return published;
    }

    @Override
    public synchronized int deletePublishedBefore(Instant cutoff) {
        int before = rows.size();
        rows.removeIf(r -> r.publishedAt != null && r.publishedAt.isBefore(cutoff));
        return before - rows.size();
    }
}
