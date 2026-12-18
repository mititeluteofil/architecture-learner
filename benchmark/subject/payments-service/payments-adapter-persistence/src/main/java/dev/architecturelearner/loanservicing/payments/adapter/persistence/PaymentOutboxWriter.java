package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.fasterxml.jackson.databind.node.JsonNodeFactory;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Component;

import java.util.UUID;

/**
 * "Sends" by inserting into {@code outbox} (ADR-0020), never into Kafka, and only inside the use case's transaction.
 * The data of each message is described by its JSON Schema in {@code contracts/commands} or {@code contracts/events};
 * amounts are decimal strings. Commands go to {@code loan.commands.v1}, events to {@code payment.events.v1}; the
 * Kafka key is always the loan id (ADR-0021).
 */
@Component
public class PaymentOutboxWriter implements PaymentMessages {

    public static final String COMMANDS_TOPIC = "loan.commands.v1";
    public static final String EVENTS_TOPIC = "payment.events.v1";

    private static final JsonNodeFactory JSON = JsonNodeFactory.instance;

    private static final String INSERT = """
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at, topic,
                                message_key)
            VALUES (:id, :aggregateType, :aggregateId, :eventType, CAST(:payload AS jsonb), CAST('{}' AS jsonb),
                    clock_timestamp(), :topic, :key)
            """;

    private final JdbcClient jdbc;

    public PaymentOutboxWriter(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void applyPaymentToLoan(UUID sagaId, UUID commandId, Payment payment) {
        ObjectNode data = JSON.objectNode();
        data.put("commandId", commandId.toString());
        data.put("sagaId", sagaId.toString());
        data.put("paymentId", payment.id().value().toString());
        data.put("loanId", payment.loanId().toString());
        data.set("amount", money(payment.amount()));
        data.put("receivedOn", payment.receivedOn().toString());
        insert("Loan", payment.loanId(), "loan.ApplyPaymentToLoan.v1", data, COMMANDS_TOPIC, payment.loanId());
    }

    @Override
    public void paymentCompleted(Payment payment, Money applied, Money refunded) {
        ObjectNode data = base(payment);
        data.set("amount", money(payment.amount()));
        data.set("applied", money(applied));
        data.set("refunded", money(refunded));
        insertEvent(payment, "payment.PaymentCompleted.v1", data);
    }

    @Override
    public void paymentRefunded(Payment payment, Money refunded, RejectionReason reason) {
        ObjectNode data = base(payment);
        data.set("refunded", money(refunded));
        data.put("reason", reason.name());
        insertEvent(payment, "payment.PaymentRefunded.v1", data);
    }

    @Override
    public void refundIssued(UUID refundId, Payment payment, Money amount) {
        ObjectNode data = JSON.objectNode();
        data.put("refundId", refundId.toString());
        data.put("paymentId", payment.id().value().toString());
        data.put("loanId", payment.loanId().toString());
        data.set("amount", money(amount));
        insertEvent(payment, "payment.RefundIssued.v1", data);
    }

    private static ObjectNode base(Payment payment) {
        ObjectNode data = JSON.objectNode();
        data.put("paymentId", payment.id().value().toString());
        data.put("loanId", payment.loanId().toString());
        return data;
    }

    private void insertEvent(Payment payment, String type, ObjectNode data) {
        insert("Payment", payment.id().value(), type, data, EVENTS_TOPIC, payment.loanId());
    }

    private void insert(String aggregateType, UUID aggregateId, String type, ObjectNode data, String topic, UUID key) {
        Transactions.requireActive("Writing to the outbox");
        jdbc.sql(INSERT)
                .param("id", UUID.randomUUID())
                .param("aggregateType", aggregateType)
                .param("aggregateId", aggregateId)
                .param("eventType", type)
                .param("payload", data.toString())
                .param("topic", topic)
                .param("key", key.toString())
                .update();
    }

    private static ObjectNode money(Money money) {
        ObjectNode node = JSON.objectNode();
        node.put("amount", money.amount().toPlainString());
        node.put("currency", money.currency().getCurrencyCode());
        return node;
    }
}
