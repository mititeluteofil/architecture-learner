package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.UUID;

/** Consumer-side deduplication (ADR-0024); call it in the transaction of the work it guards. */
public interface Inbox {

    /** Records the message id; {@code false} means it was processed before. */
    boolean firstDelivery(UUID messageId);
}
