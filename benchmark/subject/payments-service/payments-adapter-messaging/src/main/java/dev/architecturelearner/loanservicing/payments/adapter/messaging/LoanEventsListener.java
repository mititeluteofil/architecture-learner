package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.TrackLoan;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.stereotype.Component;

import java.util.Currency;
import java.util.Map;
import java.util.UUID;

/**
 * Consumes {@code loan.events.v1} only to keep {@code loan_view} up to date (ADR-0022): the loan's state after each
 * lifecycle event, and its currency from {@code LoanOriginated}. Other events, such as {@code PaymentApplied}, do not
 * change the view and are skipped.
 */
@Component
public class LoanEventsListener {

    /** Event type to the loan state it leads to. */
    static final Map<String, String> STATE_AFTER = Map.of(
            "loan.LoanOriginated.v1", "DRAFT",
            "loan.LoanActivated.v1", "ACTIVE",
            "loan.LoanDelinquent.v1", "DELINQUENT",
            "loan.LoanCured.v1", "ACTIVE",
            "loan.LoanPaidInFull.v1", "PAID_IN_FULL",
            "loan.LoanClosed.v1", "CLOSED");

    private final TrackLoan trackLoan;
    private final ObjectMapper json;

    public LoanEventsListener(TrackLoan trackLoan, ObjectMapper json) {
        this.trackLoan = trackLoan;
        this.json = json;
    }

    @KafkaListener(topics = KafkaTopics.LOAN_EVENTS, groupId = "${payments.kafka.group:payments-service}")
    public void onMessage(String envelope) {
        handle(envelope);
    }

    void handle(String envelope) {
        JsonNode root;
        try {
            root = json.readTree(envelope);
        } catch (JsonProcessingException e) {
            throw new MalformedMessageException("Message is not valid JSON", e);
        }
        if (root == null || !root.isObject() || !root.path("type").isTextual() || !root.path("id").isTextual()) {
            throw new MalformedMessageException("Message has no type or id");
        }
        String state = STATE_AFTER.get(root.get("type").asText());
        if (state == null) {
            return;
        }
        JsonNode data = root.path("data");
        try {
            UUID loanId = UUID.fromString(data.path("loanId").asText());
            JsonNode principal = data.path("principal");
            Currency currency = principal.path("currency").isTextual()
                    ? Currency.getInstance(principal.get("currency").asText()) : null;
            trackLoan.handle(UUID.fromString(root.get("id").asText()), new TrackLoan.LoanChange(loanId, state, currency));
        } catch (IllegalArgumentException e) {
            throw new MalformedMessageException("Loan event is malformed: " + e.getMessage(), e);
        }
    }
}
