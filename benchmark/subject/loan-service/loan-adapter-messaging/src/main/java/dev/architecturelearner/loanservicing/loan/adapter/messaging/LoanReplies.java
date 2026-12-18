package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;

import java.time.LocalDate;

/** The replies loan-service sends to payments-service on {@code loan.replies.v1}; schemas in contracts/messages. */
public final class LoanReplies {

    public static final String PAYMENT_APPLIED = "loan.PaymentAppliedToLoan.v1";
    public static final String PAYMENT_REJECTED = "loan.PaymentRejectedByLoan.v1";

    public enum Reason { LOAN_CLOSED, CURRENCY_MISMATCH, NOT_FOUND }

    private final ObjectMapper mapper;

    public LoanReplies(ObjectMapper mapper) {
        this.mapper = mapper;
    }

    public static boolean isReply(String eventType) {
        return PAYMENT_APPLIED.equals(eventType) || PAYMENT_REJECTED.equals(eventType);
    }

    /** JSON text of the envelope's {@code data} for {@link #PAYMENT_APPLIED}. */
    public String applied(ApplyPaymentToLoanMessage command, PaymentApplication result, LocalDate on) {
        ObjectNode data = base(command);
        data.set("applied", money(result.applied()));
        data.set("excess", money(result.excess()));
        data.put("on", on.toString());
        return write(data);
    }

    /** JSON text of the envelope's {@code data} for {@link #PAYMENT_REJECTED}. */
    public String rejected(ApplyPaymentToLoanMessage command, Reason reason) {
        ObjectNode data = base(command);
        data.put("reason", reason.name());
        return write(data);
    }

    public String headers(String type) {
        ObjectNode headers = mapper.createObjectNode();
        headers.put("ce_type", type);
        return write(headers);
    }

    private ObjectNode base(ApplyPaymentToLoanMessage command) {
        ObjectNode data = mapper.createObjectNode();
        data.put("sagaId", command.sagaId().toString());
        data.put("commandId", command.commandId().toString());
        data.put("paymentId", command.paymentId().toString());
        data.put("loanId", command.loanId());
        return data;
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
