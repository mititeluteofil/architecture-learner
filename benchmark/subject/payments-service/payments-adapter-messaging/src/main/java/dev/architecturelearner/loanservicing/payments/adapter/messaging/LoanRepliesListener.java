package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.stereotype.Component;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

/**
 * Consumes {@code loan.replies.v1} (ADR-0023, ADR-0024). The use case behind {@link HandleLoanReply} writes the
 * inbox row (keyed by the envelope id) and the saga change in one transaction. A message that cannot be read goes
 * to the dead-letter topic after no retries; a lost race with another writer is retried.
 */
@Component
public class LoanRepliesListener {

    static final String APPLIED = "loan.PaymentAppliedToLoan.v1";
    static final String REJECTED = "loan.PaymentRejectedByLoan.v1";

    private static final Logger LOG = LoggerFactory.getLogger(LoanRepliesListener.class);

    private final HandleLoanReply handleLoanReply;
    private final ObjectMapper json;

    public LoanRepliesListener(HandleLoanReply handleLoanReply, ObjectMapper json) {
        this.handleLoanReply = handleLoanReply;
        this.json = json;
    }

    @KafkaListener(topics = KafkaTopics.LOAN_REPLIES, groupId = "${payments.kafka.group:payments-service}")
    public void onMessage(String envelope) {
        handle(envelope);
    }

    void handle(String envelope) {
        JsonNode root = read(envelope);
        String type = text(root, "type");
        UUID messageId = uuid(root, "id");
        JsonNode data = root.get("data");
        if (data == null || !data.isObject()) {
            throw new MalformedMessageException("Reply has no data object");
        }
        try {
            switch (type) {
                case APPLIED -> handleLoanReply.handle(messageId, new HandleLoanReply.Applied(uuid(data, "commandId"),
                        uuid(data, "sagaId"), uuid(data, "paymentId"), money(data, "applied"), money(data, "excess")));
                case REJECTED -> handleLoanReply.handle(messageId, new HandleLoanReply.Rejected(uuid(data, "commandId"),
                        uuid(data, "sagaId"), uuid(data, "paymentId"),
                        RejectionReason.valueOf(text(data, "reason"))));
                default -> LOG.warn("Ignoring reply {} of unknown type {}", messageId, type);
            }
        } catch (InvalidPayment e) {
            throw new MalformedMessageException("Reply amount is invalid: " + e.getMessage(), e);
        } catch (IllegalArgumentException e) {
            throw new MalformedMessageException("Reply is malformed: " + e.getMessage(), e);
        }
    }

    private JsonNode read(String envelope) {
        try {
            JsonNode root = json.readTree(envelope);
            if (root == null || !root.isObject()) {
                throw new MalformedMessageException("Message is not a JSON object");
            }
            return root;
        } catch (JsonProcessingException e) {
            throw new MalformedMessageException("Message is not valid JSON", e);
        }
    }

    private static String text(JsonNode node, String field) {
        JsonNode value = node.get(field);
        if (value == null || !value.isTextual()) {
            throw new MalformedMessageException("Field " + field + " is missing or not a string");
        }
        return value.asText();
    }

    private static UUID uuid(JsonNode node, String field) {
        return UUID.fromString(text(node, field));
    }

    private static Money money(JsonNode node, String field) {
        JsonNode money = node.get(field);
        if (money == null || !money.isObject()) {
            throw new MalformedMessageException("Field " + field + " is missing or not an object");
        }
        return new Money(new BigDecimal(text(money, "amount")), Currency.getInstance(text(money, "currency")));
    }
}
