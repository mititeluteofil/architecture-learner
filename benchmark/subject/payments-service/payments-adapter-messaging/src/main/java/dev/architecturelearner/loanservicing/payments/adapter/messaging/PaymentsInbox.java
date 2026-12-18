package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import java.util.UUID;

/**
 * The inbox table as the consumers need it. Only the persistence adapter may use Spring JDBC, so payments-bootstrap
 * plugs {@code JdbcInbox} in here.
 */
public interface PaymentsInbox {

    /** Records the message id in the current transaction; false if it was already processed. */
    boolean firstDelivery(UUID messageId);
}
