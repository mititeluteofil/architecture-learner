package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.time.Instant;
import java.util.List;
import java.util.UUID;

/**
 * The relay's view of the transactional outbox (ADR-0020), so the messaging adapter needs no database access.
 * Rows are written by {@link PaymentMessagePublisher}, never through this port.
 */
public interface OutboxStore {

    /**
     * Locks up to {@code limit} unpublished messages (skipping rows another relay holds), hands them to
     * {@code handler} in order and commits what the handler reported. If the handler throws, nothing is committed.
     */
    void relayBatch(int limit, BatchHandler handler);

    /** Deletes messages published before {@code cutoff}; returns how many. */
    int deletePublishedBefore(Instant cutoff);

    interface BatchHandler {

        void handle(List<OutboxMessage> messages, Outcomes outcomes);
    }

    interface Outcomes {

        void published(UUID messageId);

        /** Counts one more failed attempt. */
        void failed(UUID messageId);
    }

    /** {@code eventType} looks like {@code payments.PaymentCompleted.v1}; {@code aggregateId} is the loan id. */
    record OutboxMessage(UUID id, String aggregateType, UUID aggregateId, String eventType, String payload,
                         Instant occurredAt, int attempts) {}
}
