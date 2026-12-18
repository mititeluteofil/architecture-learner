package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.HandleApplyPaymentCommand;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

/**
 * Consumes {@code loan.commands.v1} (ADR-0024). Parsing is all it does: the inbox, the transaction and the reply
 * belong to {@link HandleApplyPaymentCommand}. A message that cannot be parsed is a {@link MalformedCommand} and is
 * dead-lettered at once; any other failure of the handler is retried with backoff, then dead-lettered.
 */
public final class LoanCommandsListener {

    static final String APPLY_PAYMENT = "payments.ApplyPaymentToLoan.v1";

    private static final Logger LOG = LoggerFactory.getLogger(LoanCommandsListener.class);

    private final HandleApplyPaymentCommand handler;
    private final ObjectMapper mapper;

    public LoanCommandsListener(HandleApplyPaymentCommand handler, ObjectMapper mapper) {
        this.handler = handler;
        this.mapper = mapper;
    }

    @KafkaListener(id = "loan-commands", topics = KafkaTopics.LOAN_COMMANDS,
            groupId = "${loan.messaging.commands.group-id:loan-service}")
    public void onMessage(String value) {
        JsonNode envelope;
        String type;
        try {
            envelope = mapper.readTree(value);
            type = envelope.get("type").asText();
        } catch (Exception e) {
            throw new MalformedCommand("Not a command envelope", e);
        }
        if (!APPLY_PAYMENT.equals(type)) {
            LOG.warn("Ignoring a message of unknown type {} on {}", type, KafkaTopics.LOAN_COMMANDS);
            return;
        }
        handler.handle(parse(envelope));
    }

    private HandleApplyPaymentCommand.Command parse(JsonNode envelope) {
        try {
            JsonNode data = envelope.get("data");
            JsonNode amount = data.get("amount");
            return new HandleApplyPaymentCommand.Command(
                    UUID.fromString(data.get("commandId").asText()),
                    UUID.fromString(data.get("sagaId").asText()),
                    new PaymentId(UUID.fromString(data.get("paymentId").asText())),
                    new LoanId(UUID.fromString(data.get("loanId").asText())),
                    new Money(new BigDecimal(amount.get("amount").asText()),
                            Currency.getInstance(amount.get("currency").asText())));
        } catch (RuntimeException e) {
            throw new MalformedCommand("Unreadable " + APPLY_PAYMENT + " command", e);
        }
    }
}
