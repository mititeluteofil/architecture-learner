package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;

import java.time.LocalDate;
import java.util.UUID;

/**
 * The {@code ApplyPaymentToLoan} command as payments-service sends it on {@code loan.commands.v1}. The loan id and
 * amount stay text here: a value loan-service cannot use is a rejection reply, not a malformed message.
 */
public record ApplyPaymentToLoanMessage(UUID messageId, UUID sagaId, UUID commandId, UUID paymentId, String loanId,
                                        String amount, String currency, LocalDate receivedOn) {

    public static final String TYPE = "payment.ApplyPaymentToLoan.v1";

    static ApplyPaymentToLoanMessage from(Envelope envelope) {
        try {
            JsonNode data = envelope.data();
            JsonNode money = data.get("amount");
            return new ApplyPaymentToLoanMessage(envelope.id(), UUID.fromString(text(data, "sagaId")),
                UUID.fromString(text(data, "commandId")), UUID.fromString(text(data, "paymentId")),
                text(data, "loanId"), text(money, "amount"), text(money, "currency"),
                LocalDate.parse(text(data, "receivedOn")));
        } catch (RuntimeException e) {
            throw new MalformedMessageException("Malformed " + TYPE + ": " + e.getMessage(), e);
        }
    }

    /** The loan id as a UUID, or the saga id when the text is no UUID, so the reply still has a uuid key. */
    UUID replyKey() {
        try {
            return UUID.fromString(loanId);
        } catch (IllegalArgumentException e) {
            return sagaId;
        }
    }

    private static String text(JsonNode node, String field) {
        if (node == null || !node.hasNonNull(field)) {
            throw new IllegalArgumentException("missing " + field);
        }
        return node.get(field).asText();
    }
}
