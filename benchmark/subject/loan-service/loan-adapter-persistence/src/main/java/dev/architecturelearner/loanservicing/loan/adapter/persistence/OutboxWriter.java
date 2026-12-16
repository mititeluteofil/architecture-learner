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
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
            VALUES (:id, :aggregateType, :aggregateId, :eventType, CAST(:payload AS jsonb), CAST(:headers AS jsonb),
                    clock_timestamp())
            """;

    private final JdbcClient jdbc;

    public OutboxWriter(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void publish(List<LoanEvent> events) {
        Transactions.requireActive("Writing to the outbox");
        for (LoanEvent event : events) {
            OutboxEvents.Mapped mapped = OutboxEvents.map(event);
            jdbc.sql(INSERT)
                    .param("id", UUID.randomUUID())
                    .param("aggregateType", OutboxEvents.AGGREGATE_TYPE)
                    .param("aggregateId", event.loanId().value())
                    .param("eventType", mapped.type())
                    .param("payload", mapped.data().toString())
                    .param("headers", "{}")
                    .update();
        }
    }
}
