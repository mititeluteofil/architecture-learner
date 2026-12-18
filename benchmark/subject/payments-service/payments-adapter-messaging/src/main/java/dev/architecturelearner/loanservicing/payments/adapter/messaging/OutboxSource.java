package dev.architecturelearner.loanservicing.payments.adapter.messaging;

/**
 * The outbox as the relay needs it. The relay may not read the table itself (only the persistence adapter may use
 * Spring JDBC), so payments-bootstrap plugs the JDBC outbox in here.
 */
public interface OutboxSource {

    /**
     * In one transaction: hands up to {@code limit} unpublished messages to the handler, oldest first. A message is
     * marked published after the handler returns; if it throws, that message's attempts is incremented and the
     * batch stops. Returns the number published.
     */
    int relayBatch(int limit, Handler handler);

    @FunctionalInterface
    interface Handler {
        void handle(OutboxMessage message) throws Exception;
    }
}
