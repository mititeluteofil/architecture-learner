package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

/**
 * Consumes {@code loan.replies.v1} (ADR-0024). It only parses: the inbox, the transaction and the saga belong to
 * {@link HandleLoanReply}. The inbox key is the envelope id, which is the same on every redelivery of one message.
 */
public final class LoanRepliesListener {

    static final String APPLIED = "loan.PaymentAppliedToLoan.v1";
    static final String REJECTED = "loan.PaymentRejectedByLoan.v1";

    private static final Logger LOG = LoggerFactory.getLogger(LoanRepliesListener.class);

    private final HandleLoanReply handler;
    private final ObjectMapper mapper;

    public LoanRepliesListener(HandleLoanReply handler, ObjectMapper mapper) {
        this.handler = handler;
        this.mapper = mapper;
    }

    @KafkaListener(id = "loan-replies", topics = KafkaTopics.LOAN_REPLIES,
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
        if (!APPLIED.equals(type) && !REJECTED.equals(type)) {
            LOG.warn("Ignoring a message of unknown type {} on {}", type, KafkaTopics.LOAN_REPLIES);
            return;
        }
        handler.handle(parse(type, envelope));
    }

    static HandleLoanReply.Reply parse(String type, JsonNode envelope) {
        try {
            JsonNode data = envelope.get("data");
            UUID messageId = UUID.fromString(envelope.get("id").asText());
            UUID sagaId = UUID.fromString(data.get("sagaId").asText());
            UUID commandId = UUID.fromString(data.get("commandId").asText());
            if (APPLIED.equals(type)) {
                return new HandleLoanReply.Applied(messageId, sagaId, commandId, money(data.get("applied")),
                        money(data.get("excess")));
            }
            return new HandleLoanReply.Rejected(messageId, sagaId, commandId,
                    RejectionReason.valueOf(data.get("reason").asText()));
        } catch (RuntimeException e) {
            throw new MalformedMessage("Unreadable " + type + " reply", e);
        }
    }

    private static Money money(JsonNode node) {
        return new Money(new BigDecimal(node.get("amount").asText()), Currency.getInstance(node.get("currency").asText()));
    }
}
