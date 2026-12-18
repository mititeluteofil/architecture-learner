package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import java.time.Instant;
import java.util.List;
import java.util.UUID;

/**
 * What the relay and the janitor need from the outbox table. The messaging adapter may not use Spring JDBC or
 * depend on the persistence adapter, so bootstrap implements this over the persistence adapter's SQL.
 * {@link #lockBatch} and the calls that follow it are made inside one transaction.
 */
public interface Outbox {

    /**
     * A stored command or event; {@code payload} is the JSON of the envelope's {@code data}, {@code topic} where it
     * goes and {@code key} the Kafka key (the loan id, ADR-0021).
     */
    record Message(UUID id, String aggregateType, UUID aggregateId, String eventType, String payload,
                   Instant occurredAt, String topic, String key) {
    }

    /** Locks unpublished messages, oldest first, skipping those another relay holds; per aggregate in order. */
    List<Message> lockBatch(int limit);

    void markPublished(UUID id);

    /** Counts a failed attempt to send. */
    void recordFailure(UUID id);

    /** Deletes published messages whose publication is older than {@code cutoff}; returns how many. */
    int deletePublishedBefore(Instant cutoff);
}
