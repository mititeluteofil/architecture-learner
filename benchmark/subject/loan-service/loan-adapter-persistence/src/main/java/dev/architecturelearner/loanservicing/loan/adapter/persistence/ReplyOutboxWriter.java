package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.sql.Timestamp;
import java.time.Clock;
import java.time.temporal.ChronoUnit;
import java.util.UUID;

/**
 * Writes replies into the same {@code outbox} table as the events (ADR-0020), in the caller's transaction. The relay
 * routes them by type to {@code loan.replies.v1}. The row holds the reply's {@code data} (the shape in
 * {@code contracts/events/loan}); the aggregate is the loan, so the key is the loan id.
 */
public final class ReplyOutboxWriter implements LoanReplyPublisher {

    private final JdbcClient jdbc;
    private final ObjectMapper mapper;
    private final Clock clock;

    public ReplyOutboxWriter(JdbcClient jdbc, ObjectMapper mapper, Clock clock) {
        this.jdbc = jdbc;
        this.mapper = mapper;
        this.clock = clock;
    }

    @Override
    public void publish(LoanReply reply) {
        jdbc.sql("""
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                VALUES (:id, :type, :aggregate, :eventType, :payload::jsonb, '{}'::jsonb, :occurredAt)
                """)
                .param("id", UUID.randomUUID())
                .param("type", OutboxWriter.AGGREGATE_TYPE)
                .param("aggregate", reply.loanId().value())
                .param("eventType", eventType(reply))
                .param("payload", data(reply).toString())
                .param("occurredAt", Timestamp.from(clock.instant().truncatedTo(ChronoUnit.MICROS)))
                .update();
    }

    static String eventType(LoanReply reply) {
        return "loan." + reply.getClass().getSimpleName() + ".v1";
    }

    /** Exhaustive over the sealed replies. */
    private ObjectNode data(LoanReply reply) {
        ObjectNode data = mapper.createObjectNode()
                .put("sagaId", reply.sagaId().toString())
                .put("commandId", reply.commandId().toString())
                .put("paymentId", reply.paymentId().value().toString())
                .put("loanId", reply.loanId().toString());
        switch (reply) {
            case PaymentAppliedToLoan r -> {
                data.set("applied", money(r.applied()));
                data.set("excess", money(r.excess()));
            }
            case PaymentRejectedByLoan r -> data.put("reason", r.reason().name());
        }
        return data;
    }

    private ObjectNode money(Money money) {
        return mapper.createObjectNode().put("amount", money.amount().toPlainString())
                .put("currency", money.currency().getCurrencyCode());
    }
}
