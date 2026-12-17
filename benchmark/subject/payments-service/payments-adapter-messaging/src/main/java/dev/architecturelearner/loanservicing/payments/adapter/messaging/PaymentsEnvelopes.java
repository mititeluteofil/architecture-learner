package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentFailed;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.event.RefundIssued;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.time.Instant;
import java.util.UUID;

/**
 * CloudEvents-attribute JSON envelopes {@code { id, type, source, subject, time, dataschema, data }} for what
 * payments-service sends (ADR-0021). The outbox stores the whole envelope, because the command's envelope id is the
 * command id and must stay the same when the command is resent.
 */
public final class PaymentsEnvelopes {

    public static final String SOURCE = "/payments-service";
    public static final String APPLY_PAYMENT_TO_LOAN = "payment.ApplyPaymentToLoan.v1";

    /** A finished envelope and where it goes. */
    public record Outgoing(String topic, String key, String type, String envelopeJson, String headersJson) {}

    private final ObjectMapper mapper;

    public PaymentsEnvelopes(ObjectMapper mapper) {
        this.mapper = mapper;
    }

    /** The command to loan-service, keyed by loan id; its envelope id is the command id. */
    public Outgoing applyPaymentToLoan(SagaMessages.ApplyPaymentToLoan command, Instant now) {
        ObjectNode data = mapper.createObjectNode();
        data.put("sagaId", command.sagaId().toString());
        data.put("commandId", command.commandId().toString());
        data.put("paymentId", command.paymentId().toString());
        data.put("loanId", command.loanId().toString());
        data.set("amount", money(command.amount()));
        data.put("receivedOn", command.receivedOn().toString());
        return outgoing(KafkaTopics.LOAN_COMMANDS, command.loanId().toString(), APPLY_PAYMENT_TO_LOAN,
            command.commandId().value(), command.loanId().value(), now,
            "contracts/messages/ApplyPaymentToLoan.v1.json", data);
    }

    /** {@code payment.PaymentCompleted.v1} on {@code payment.events.v1}, keyed by loan id. */
    public Outgoing event(PaymentEvent event, UUID messageId, Instant now) {
        String type = eventType(event);
        ObjectNode data = mapper.createObjectNode();
        data.put("paymentId", event.paymentId().toString());
        data.put("loanId", event.loanId().toString());
        switch (event) {
            case PaymentCompleted e -> {
                data.set("amount", money(e.amount()));
                data.set("applied", money(e.applied()));
                data.set("refunded", money(e.refunded()));
            }
            case PaymentRefunded e -> {
                data.set("refunded", money(e.refunded()));
                data.put("reason", e.reason().name());
            }
            case RefundIssued e -> {
                data.put("refundId", e.refundId().toString());
                data.set("amount", money(e.amount()));
                data.put("cause", e.cause().name());
            }
            case PaymentFailed e -> data.put("reason", e.reason());
        }
        data.put("on", event.on().toString());
        String name = type.split("\\.")[1];
        return outgoing(KafkaTopics.PAYMENT_EVENTS, event.loanId().toString(), type, messageId,
            event.loanId().value(), now, "contracts/events/payment/" + name + ".v1.json", data);
    }

    public static String eventType(PaymentEvent event) {
        return "payment." + event.getClass().getSimpleName() + ".v1";
    }

    private Outgoing outgoing(String topic, String key, String type, UUID id, UUID subject, Instant time,
                              String dataSchema, ObjectNode data) {
        ObjectNode envelope = mapper.createObjectNode();
        envelope.put("id", id.toString());
        envelope.put("type", type);
        envelope.put("source", SOURCE);
        envelope.put("subject", subject.toString());
        envelope.put("time", time.toString());
        envelope.put("dataschema", dataSchema);
        envelope.set("data", data);
        ObjectNode headers = mapper.createObjectNode();
        headers.put("ce_type", type);
        return new Outgoing(topic, key, type, write(envelope), write(headers));
    }

    private ObjectNode money(Money money) {
        ObjectNode node = mapper.createObjectNode();
        node.put("amount", money.amount().toPlainString());
        node.put("currency", money.currency().getCurrencyCode());
        return node;
    }

    private String write(ObjectNode node) {
        try {
            return mapper.writeValueAsString(node);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException(e);
        }
    }
}
