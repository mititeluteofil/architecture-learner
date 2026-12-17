package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.transaction.support.TransactionOperations;

import java.math.BigDecimal;
import java.util.Currency;

/**
 * Consumes loan-service's replies on {@code loan.replies.v1} and feeds them to the saga. Inbox insert and saga step
 * are one transaction (ADR-0024), so a duplicate is a no-op and a failure leaves nothing behind.
 */
public class LoanReplyListener {

    public static final String PAYMENT_APPLIED = "loan.PaymentAppliedToLoan.v1";
    public static final String PAYMENT_REJECTED = "loan.PaymentRejectedByLoan.v1";

    private static final Logger log = LoggerFactory.getLogger(LoanReplyListener.class);

    private final HandleLoanReply handler;
    private final PaymentsInbox inbox;
    private final TransactionOperations transaction;
    private final ObjectMapper mapper;

    public LoanReplyListener(HandleLoanReply handler, PaymentsInbox inbox, TransactionOperations transaction,
                             ObjectMapper mapper) {
        this.handler = handler;
        this.inbox = inbox;
        this.transaction = transaction;
        this.mapper = mapper;
    }

    @KafkaListener(topics = KafkaTopics.LOAN_REPLIES, autoStartup = "${payments.consumer.enabled:true}")
    public void onReply(ConsumerRecord<String, String> record) {
        Envelope envelope = Envelope.parse(mapper, record.value());
        HandleLoanReply.Reply reply = switch (envelope.type()) {
            case PAYMENT_APPLIED -> applied(envelope);
            case PAYMENT_REJECTED -> rejected(envelope);
            default -> null;
        };
        if (reply == null) {
            log.warn("Ignoring unknown reply type {} (message {})", envelope.type(), envelope.id());
            return;
        }
        transaction.executeWithoutResult(status -> {
            if (inbox.firstDelivery(envelope.id())) {
                handler.handle(reply);
            } else {
                log.info("Reply {} was already processed, skipping", envelope.id());
            }
        });
    }

    private static HandleLoanReply.Reply applied(Envelope envelope) {
        return new HandleLoanReply.Applied(new SagaId(envelope.uuid("sagaId")), new CommandId(envelope.uuid("commandId")),
            money(envelope, "applied"), money(envelope, "excess"));
    }

    private static HandleLoanReply.Reply rejected(Envelope envelope) {
        try {
            return new HandleLoanReply.Rejected(new SagaId(envelope.uuid("sagaId")),
                new CommandId(envelope.uuid("commandId")), RejectionReason.valueOf(envelope.text("reason")));
        } catch (IllegalArgumentException e) {
            throw new MalformedMessageException("Unknown rejection reason in " + envelope.type(), e);
        }
    }

    private static Money money(Envelope envelope, String field) {
        try {
            var node = envelope.node(field);
            return new Money(new BigDecimal(node.get("amount").asText()),
                Currency.getInstance(node.get("currency").asText()));
        } catch (RuntimeException e) {
            if (e instanceof MalformedMessageException malformed) {
                throw malformed;
            }
            throw new MalformedMessageException("Bad " + field + " in " + envelope.type() + ": " + e.getMessage(), e);
        }
    }
}
