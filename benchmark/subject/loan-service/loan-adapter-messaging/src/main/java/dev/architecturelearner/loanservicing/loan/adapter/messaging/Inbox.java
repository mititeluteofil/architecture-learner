package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.util.UUID;

/**
 * Consumer-side deduplication (ADR-0024). Bootstrap implements it over the persistence adapter's {@code inbox}
 * table. It must be called inside the transaction of the work it guards.
 */
public interface Inbox {

    /** Records the message id; {@code false} means it was processed before and must be skipped. */
    boolean firstDelivery(UUID messageId);
}
