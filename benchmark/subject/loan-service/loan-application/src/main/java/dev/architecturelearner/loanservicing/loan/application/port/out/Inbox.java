package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.util.UUID;

/**
 * The consumer side of at-least-once delivery (ADR-0024). The mark is written in the same transaction as the work it
 * guards, so a duplicate is recognised exactly when the first attempt committed.
 */
public interface Inbox {

    /** Records {@code messageId} and returns true, or returns false if it was recorded before. */
    boolean firstTime(UUID messageId);
}
