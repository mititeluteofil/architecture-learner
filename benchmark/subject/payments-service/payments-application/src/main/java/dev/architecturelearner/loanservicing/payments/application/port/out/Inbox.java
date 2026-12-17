package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.UUID;

/** Records messages already handled, in the transaction of the work they guard (ADR-0024). */
public interface Inbox {

    /** Records {@code messageId} and returns true, or returns false if it was recorded before. */
    boolean firstTime(UUID messageId);
}
