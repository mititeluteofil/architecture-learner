package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import org.springframework.kafka.annotation.KafkaListener;

import java.util.Currency;
import java.util.Map;
import java.util.UUID;

/**
 * Consumes {@code loan.events.v1} only to cache the loan's currency and state in {@code loan_view} (ADR-0022).
 * Events that change neither are skipped.
 */
public final class LoanEventsListener {

    /** The state each lifecycle event leaves the loan in. */
    static final Map<String, String> STATE_AFTER = Map.of(
            "loan.LoanOriginated.v1", "DRAFT",
            "loan.LoanActivated.v1", "ACTIVE",
            "loan.LoanDelinquent.v1", "DELINQUENT",
            "loan.LoanCured.v1", "ACTIVE",
            "loan.LoanPaidInFull.v1", "PAID_IN_FULL",
            "loan.LoanClosed.v1", "CLOSED");

    private final HandleLoanEvent handler;
    private final ObjectMapper mapper;

    public LoanEventsListener(HandleLoanEvent handler, ObjectMapper mapper) {
        this.handler = handler;
        this.mapper = mapper;
    }

    @KafkaListener(id = "loan-events", topics = KafkaTopics.LOAN_EVENTS,
            groupId = "${payments.messaging.group-id:payments-service}")
    public void onMessage(String value) {
        JsonNode envelope;
        String type;
        try {
            envelope = mapper.readTree(value);
            type = envelope.get("type").asText();
        } catch (Exception e) {
            throw new MalformedMessage("Not an envelope", e);
        }
        String state = STATE_AFTER.get(type);
        if (state == null) {
            return;
        }
        HandleLoanEvent.Command command;
        try {
            JsonNode data = envelope.get("data");
            Currency currency = "loan.LoanOriginated.v1".equals(type)
                    ? Currency.getInstance(data.get("principal").get("currency").asText()) : null;
            command = new HandleLoanEvent.Command(UUID.fromString(envelope.get("id").asText()),
                    new LoanId(UUID.fromString(data.get("loanId").asText())), state, currency);
        } catch (RuntimeException e) {
            throw new MalformedMessage("Unreadable " + type + " event", e);
        }
        handler.handle(command);
    }
}
