package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.util.UUID;

/**
 * The inbox table as the command consumer needs it. Only the persistence adapter may use Spring JDBC, so
 * loan-bootstrap plugs {@code JdbcInbox} in here.
 */
public interface CommandInbox {

    /** Records the message id in the current transaction; false if it was already processed. */
    boolean firstDelivery(UUID messageId);
}
