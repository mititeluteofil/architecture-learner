package dev.architecturelearner.loanservicing.loan.bootstrap.bridge;

import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxMessage;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxSource;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcOutboxStore;

import java.time.Instant;

/** Presents the persistence adapter's outbox store as the messaging adapter's {@link OutboxSource}. */
final class JdbcOutboxSource implements OutboxSource {

    private final JdbcOutboxStore store;

    JdbcOutboxSource(JdbcOutboxStore store) {
        this.store = store;
    }

    @Override
    public int relayBatch(int limit, Handler handler) {
        return store.relayBatch(limit, row -> handler.handle(new OutboxMessage(row.id(), row.aggregateType(),
            row.aggregateId(), row.eventType(), row.payload(), row.headers(), row.occurredAt(), row.attempts())));
    }

    @Override
    public int deletePublishedBefore(Instant cutoff) {
        return store.deletePublishedBefore(cutoff);
    }
}
