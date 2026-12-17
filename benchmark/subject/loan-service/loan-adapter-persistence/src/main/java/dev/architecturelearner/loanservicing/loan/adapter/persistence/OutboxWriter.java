package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Component;

import java.util.List;
import java.util.UUID;

/**
 * "Publishes" by inserting into {@code outbox} (ADR-0020), never into Kafka. It refuses to run outside the
 * loan's transaction, so an event can neither outlive a rolled-back change nor be written without one.
 * <p>
 * {@code occurred_at} is the database's {@code clock_timestamp()}, one insert per event: {@code now()} is the
 * transaction start and would tie for events written together (a payment that also pays the loan in full).
 */
@Component
public class OutboxWriter implements LoanEventPublisher {

    private static final String INSERT = """
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at, topic)
            VALUES (:id, :aggregateType, :aggregateId, :eventType, CAST(:payload AS jsonb), CAST(:headers AS jsonb),
                    clock_timestamp(), :topic)
            """;

    public static final String EVENTS_TOPIC = "loan.events.v1";
    public static final String REPLIES_TOPIC = "loan.replies.v1";

    private final JdbcClient jdbc;

    public OutboxWriter(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void publish(List<LoanEvent> events) {
        Transactions.requireActive("Writing to the outbox");
        for (LoanEvent event : events) {
            OutboxEvents.Mapped mapped = OutboxEvents.map(event);
            insert(event.loanId().value(), mapped.type(), mapped.data().toString(), EVENTS_TOPIC);
        }
    }

    /**
     * Writes a reply to {@code loan.replies.v1} (ADR-0024), in the caller's transaction like every outbox row.
     * {@code eventType} is e.g. {@code loan.PaymentAppliedToLoan.v1}; {@code dataJson} is the envelope's data.
     */
    public void appendReply(UUID loanId, String eventType, String dataJson) {
        Transactions.requireActive("Writing a reply to the outbox");
        insert(loanId, eventType, dataJson, REPLIES_TOPIC);
    }

    private void insert(UUID loanId, String eventType, String dataJson, String topic) {
        jdbc.sql(INSERT)
                .param("id", UUID.randomUUID())
                .param("aggregateType", OutboxEvents.AGGREGATE_TYPE)
                .param("aggregateId", loanId)
                .param("eventType", eventType)
                .param("payload", dataJson)
                .param("headers", "{}")
                .param("topic", topic)
                .update();
    }
}
