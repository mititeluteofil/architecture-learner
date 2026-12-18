package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;

/**
 * What {@link OutboxWriter} needs to turn an event into an outbox row. Adapters may not depend on each other,
 * so the messaging adapter's serializer is plugged in by loan-bootstrap.
 */
public interface OutboxEventSerializer {

    Serialized serialize(LoanEvent event);

    /** Event type, and the JSON text of the payload and headers columns. */
    record Serialized(String eventType, String payloadJson, String headersJson) {}
}
