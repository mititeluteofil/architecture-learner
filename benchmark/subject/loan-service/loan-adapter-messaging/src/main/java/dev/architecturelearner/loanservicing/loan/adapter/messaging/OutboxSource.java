package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.time.Instant;

/**
 * The outbox as the relay needs it. The relay may not read the table itself (only the persistence adapter may
 * use Spring JDBC), so loan-bootstrap plugs the JDBC store in here.
 */
public interface OutboxSource {

    /**
     * In one transaction: hands up to {@code limit} unpublished messages to the handler, oldest first. A message is
     * marked published after the handler returns; if it throws, that message's attempts is incremented and the
     * batch stops. Returns the number published.
     */
    int relayBatch(int limit, Handler handler);

    /** Deletes published messages older than the cutoff; returns how many. */
    int deletePublishedBefore(Instant cutoff);

    @FunctionalInterface
    interface Handler {
        void handle(OutboxMessage message) throws Exception;
    }
}
