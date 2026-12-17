package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;

import java.time.Instant;
import java.util.UUID;

/**
 * CloudEvents-attribute JSON envelope {@code { id, type, source, subject, time, dataschema, data }} (ADR-0021).
 * The outbox stores {@code data} and the type; the envelope is assembled when the row is relayed.
 */
public final class EventEnvelopeSerializer {

    public static final String SOURCE = "/loan-service";

    private final ObjectMapper mapper;

    public EventEnvelopeSerializer(ObjectMapper mapper) {
        this.mapper = mapper;
    }

    /** {@code loan.PaymentApplied.v1}; a breaking change would add a {@code .v2} type. */
    public String eventType(LoanEvent event) {
        return "loan." + event.getClass().getSimpleName() + ".v1";
    }

    /** JSON text of the envelope's {@code data} member. */
    public String data(LoanEvent event) {
        ObjectNode data = mapper.createObjectNode();
        data.put("loanId", event.loanId().toString());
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
        return write(data);
    }

    /** JSON text of the outbox {@code headers} column, copied onto the Kafka record. */
    public String headers(LoanEvent event) {
        ObjectNode headers = mapper.createObjectNode();
        headers.put("ce_type", eventType(event));
        return write(headers);
    }

    /** Builds the envelope for one outbox row; {@code dataJson} is embedded as the {@code data} member. */
    public String envelope(UUID id, String type, UUID subject, Instant time, String dataJson) {
        try {
            ObjectNode envelope = mapper.createObjectNode();
            envelope.put("id", id.toString());
            envelope.put("type", type);
            envelope.put("source", SOURCE);
            envelope.put("subject", subject.toString());
            envelope.put("time", time.toString());
            envelope.put("dataschema", dataSchema(type));
            envelope.set("data", mapper.readTree(dataJson));
            return write(envelope);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Outbox payload is not JSON", e);
        }
    }

    /**
     * {@code loan.PaymentApplied.v1} to {@code contracts/events/loan/PaymentApplied.v1.json}. Replies are not events,
     * so theirs sit in {@code contracts/messages/}.
     */
    static String dataSchema(String type) {
        String[] parts = type.split("\\.");
        if (LoanReplies.isReply(type)) {
            return "contracts/messages/" + parts[1] + "." + parts[2] + ".json";
        }
        return "contracts/events/" + parts[0] + "/" + parts[1] + "." + parts[2] + ".json";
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
