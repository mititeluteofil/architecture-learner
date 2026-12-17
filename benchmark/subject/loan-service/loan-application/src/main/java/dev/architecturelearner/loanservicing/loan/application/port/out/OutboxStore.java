package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.time.Instant;
import java.util.List;
import java.util.UUID;

/**
 * The relay's view of the transactional outbox (ADR-0020), so the messaging adapter needs no database access.
 * Rows are written by {@link LoanEventPublisher}, never through this port.
 */
public interface OutboxStore {

    /**
     * Locks up to {@code limit} unpublished messages (skipping rows another relay holds), hands them to
     * {@code handler} in order and commits what the handler reported. If the handler throws, nothing is
     * committed. A loan's message is never offered while an earlier unpublished message of that loan is held
     * elsewhere, so replicas cannot overtake each other.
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

    /** {@code payload} is the event's {@code data} as JSON; {@code eventType} looks like {@code loan.PaymentApplied.v1}. */
    record OutboxMessage(UUID id, String aggregateType, UUID aggregateId, String eventType, String payload,
                         Instant occurredAt, int attempts) {}
}
