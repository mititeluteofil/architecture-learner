package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.time.temporal.ChronoUnit;
import java.util.List;
import java.util.UUID;

/**
 * Writes events into {@code outbox} inside the caller's transaction instead of sending them (ADR-0020).
 * Events from one command share a clock reading, so they are spaced 1 µs apart to keep their order
 * (the relay sorts by {@code occurred_at}).
 */
public final class OutboxWriter implements LoanEventPublisher {

    static final String AGGREGATE_TYPE = "Loan";

    private final JdbcClient jdbc;
    private final Clock clock;
    private final OutboxEventSerializer serializer;

    public OutboxWriter(JdbcClient jdbc, Clock clock, OutboxEventSerializer serializer) {
        this.jdbc = jdbc;
        this.clock = clock;
        this.serializer = serializer;
    }

    @Override
    public void publish(List<LoanEvent> events) {
        Instant base = clock.instant().truncatedTo(ChronoUnit.MICROS);
        for (int i = 0; i < events.size(); i++) {
            LoanEvent event = events.get(i);
            var serialized = serializer.serialize(event);
            jdbc.sql("""
                    INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                    VALUES (:id, :type, :aggregate, :eventType, CAST(:payload AS jsonb), CAST(:headers AS jsonb),
                            :occurredAt)
                    """)
                .param("id", UUID.randomUUID())
                .param("type", AGGREGATE_TYPE)
                .param("aggregate", event.loanId().value())
                .param("eventType", serialized.eventType())
                .param("payload", serialized.payloadJson())
                .param("headers", serialized.headersJson())
                .param("occurredAt", OffsetDateTime.ofInstant(base.plus(i, ChronoUnit.MICROS), ZoneOffset.UTC))
                .update();
        }
    }
}
