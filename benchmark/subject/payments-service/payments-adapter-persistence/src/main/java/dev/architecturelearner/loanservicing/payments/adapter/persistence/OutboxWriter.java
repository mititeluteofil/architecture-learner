package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.time.temporal.ChronoUnit;
import java.util.UUID;

/**
 * Writes commands and events into the {@code outbox} table (ADR-0020), in the caller's transaction. The row holds the
 * message's {@code data} (the shapes in {@code contracts/events/payments}) and its type, such as
 * {@code payments.ApplyPaymentToLoan.v1}; the relay builds the envelope and picks the topic. The aggregate is the
 * loan, so the Kafka key is the loan id (ADR-0021).
 */
public final class OutboxWriter implements PaymentMessagePublisher {

    static final String AGGREGATE_TYPE = "payment";

    private final JdbcClient jdbc;
    private final ObjectMapper mapper;
    private final Clock clock;

    public OutboxWriter(JdbcClient jdbc, ObjectMapper mapper, Clock clock) {
        this.jdbc = jdbc;
        this.mapper = mapper;
        this.clock = clock;
    }

    @Override
    public void publish(PaymentMessage message) {
        jdbc.sql("""
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                VALUES (:id, :type, :aggregate, :eventType, :payload::jsonb, '{}'::jsonb, :occurredAt)
                """)
                .param("id", UUID.randomUUID())
                .param("type", AGGREGATE_TYPE)
                .param("aggregate", message.loanId().value())
                .param("eventType", eventType(message))
                .param("payload", data(message).toString())
                .param("occurredAt", Rows.timestamp(clock.instant().truncatedTo(ChronoUnit.MICROS)))
                .update();
    }

    static String eventType(PaymentMessage message) {
        return "payments." + message.getClass().getSimpleName() + ".v1";
    }

    /** Exhaustive over the sealed messages: a new one does not compile until it is mapped. */
    private ObjectNode data(PaymentMessage message) {
        ObjectNode data = mapper.createObjectNode();
        switch (message) {
            case ApplyPaymentToLoan m -> {
                data.put("sagaId", m.sagaId().toString()).put("commandId", m.commandId().toString())
                        .put("paymentId", m.paymentId().toString()).put("loanId", m.loanId().toString());
                data.set("amount", money(m.amount()));
                data.put("receivedOn", m.receivedOn().toString());
            }
            case RefundRequested m -> {
                data.put("refundId", m.refundId().toString()).put("sagaId", m.sagaId().toString())
                        .put("paymentId", m.paymentId().toString()).put("loanId", m.loanId().toString());
                data.set("amount", money(m.amount()));
                data.put("reason", m.reason().name());
            }
            case PaymentCompleted m -> {
                data.put("paymentId", m.paymentId().toString()).put("sagaId", m.sagaId().toString())
                        .put("loanId", m.loanId().toString());
                data.set("amount", money(m.amount()));
                data.set("applied", money(m.applied()));
                data.set("refunded", money(m.refunded()));
            }
            case PaymentRefunded m -> {
                data.put("paymentId", m.paymentId().toString()).put("sagaId", m.sagaId().toString())
                        .put("loanId", m.loanId().toString());
                data.set("amount", money(m.amount()));
                data.put("reason", m.reason().name());
            }
        }
        return data;
    }

    private ObjectNode money(Money money) {
        return mapper.createObjectNode().put("amount", money.amount().toPlainString())
                .put("currency", money.currency().getCurrencyCode());
    }
}
