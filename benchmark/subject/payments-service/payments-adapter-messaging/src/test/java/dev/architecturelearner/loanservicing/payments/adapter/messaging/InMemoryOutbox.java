package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import java.time.Instant;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.UUID;

/** Behaves like the JDBC outbox (same {@link OutboxSource} contract) so the relay can be tested alone. */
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

    Row add(PaymentsEnvelopes.Outgoing outgoing, Instant occurredAt) {
        Row row = new Row(new OutboxMessage(UUID.randomUUID(), outgoing.topic(), outgoing.key(), outgoing.type(),
            outgoing.envelopeJson(), outgoing.headersJson(), occurredAt, 0));
        rows.add(row);
        return row;
    }

    @Override
    public synchronized int relayBatch(int limit, Handler handler) {
        List<Row> batch = rows.stream().filter(r -> r.publishedAt == null)
            .sorted(Comparator.comparing(r -> r.message.occurredAt())).limit(limit).toList();
        int published = 0;
        for (Row row : batch) {
            try {
                handler.handle(row.message);
            } catch (Exception e) {
                row.attempts++;
                break;
            }
            row.publishedAt = Instant.now();
            published++;
        }
        return published;
    }
}
