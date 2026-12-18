package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.time.Instant;
import java.time.temporal.ChronoUnit;
import java.util.List;
import java.util.UUID;

/**
 * Writes events into the {@code outbox} table (ADR-0020), in the caller's transaction; nothing reaches Kafka here.
 * The row holds the event's {@code data} (the shape in {@code contracts/events/loan}) and its type, such as
 * {@code loan.PaymentApplied.v1}; the envelope is built when the relay sends it.
 */
public final class OutboxWriter implements LoanEventPublisher {

    static final String AGGREGATE_TYPE = "loan";

    private final JdbcClient jdbc;
    private final ObjectMapper mapper;
    private final Clock clock;

    public OutboxWriter(JdbcClient jdbc, ObjectMapper mapper, Clock clock) {
        this.jdbc = jdbc;
        this.mapper = mapper;
        this.clock = clock;
    }

    /** Events of one save get timestamps 1 microsecond apart, so their order survives {@code ORDER BY occurred_at}. */
    @Override
    public void publish(List<LoanEvent> events) {
        Instant base = clock.instant().truncatedTo(ChronoUnit.MICROS);
        for (int i = 0; i < events.size(); i++) {
            LoanEvent event = events.get(i);
            jdbc.sql("""
                    INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                    VALUES (:id, :type, :aggregate, :eventType, :payload::jsonb, '{}'::jsonb, :occurredAt)
                    """)
                    .param("id", UUID.randomUUID())
                    .param("type", AGGREGATE_TYPE)
                    .param("aggregate", event.loanId().value())
                    .param("eventType", eventType(event))
                    .param("payload", data(event).toString())
                    .param("occurredAt", java.sql.Timestamp.from(base.plus(i, ChronoUnit.MICROS)))
                    .update();
        }
    }

    static String eventType(LoanEvent event) {
        return "loan." + event.getClass().getSimpleName() + ".v1";
    }

    /** Exhaustive over the sealed events: a new event type does not compile until it is mapped. */
    private ObjectNode data(LoanEvent event) {
        ObjectNode data = mapper.createObjectNode().put("loanId", event.loanId().toString());
        switch (event) {
            case LoanOriginated e -> {
                data.put("borrowerId", e.borrower().value().toString());
                data.set("principal", money(e.principal()));
                data.put("annualInterestRatePercent", e.rate().annualPercent().toPlainString());
                data.put("termMonths", e.term().months());
                data.put("firstDueDate", e.firstDue().toString());
            }
            case LoanActivated e -> data.put("on", e.on().toString());
            case PaymentApplied e -> {
                data.put("paymentId", e.paymentId().value().toString());
                data.set("applied", money(e.applied()));
                data.set("excess", money(e.excess()));
                data.put("on", e.on().toString());
            }
            case LoanDelinquent e -> {
                data.put("on", e.on().toString());
                data.put("daysPastDue", e.daysPastDue());
            }
            case LoanCured e -> data.put("on", e.on().toString());
            case LoanPaidInFull e -> data.put("on", e.on().toString());
            case LoanClosed e -> data.put("on", e.on().toString());
        }
        return data;
    }

    private ObjectNode money(Money money) {
        return mapper.createObjectNode().put("amount", money.amount().toPlainString())
                .put("currency", money.currency().getCurrencyCode());
    }
}
