package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionOperations;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/**
 * Handles {@code loan.ApplyPaymentToLoan.v1} (ADR-0023, ADR-0024). The inbox row, the payment and the reply
 * are one transaction, so a redelivered command changes nothing and an applied payment always has its reply.
 * <p>
 * The inbox key is the {@code commandId}, not the envelope id: the saga sweeper resends a command with the same
 * {@code commandId} but a new envelope id, and the payment must still be applied once.
 * <p>
 * A {@link DomainException} the reply can express becomes {@code PaymentRejectedByLoan}, written in a second
 * transaction (the first one is rolled back, so the loan is untouched). Errors it cannot express
 * ({@code InvalidAmount}, a date before activation) propagate and end on the dead-letter topic.
 */
@Component
public class ApplyPaymentCommandListener {

    static final String APPLIED = "loan.PaymentAppliedToLoan.v1";
    static final String REJECTED = "loan.PaymentRejectedByLoan.v1";

    private static final Logger LOG = LoggerFactory.getLogger(ApplyPaymentCommandListener.class);

    private final ApplyPayment applyPayment;
    private final Inbox inbox;
    private final ReplyOutbox replies;
    private final TransactionOperations transaction;
    private final ObjectMapper json;

    public ApplyPaymentCommandListener(ApplyPayment applyPayment, Inbox inbox, ReplyOutbox replies,
                                       TransactionOperations transaction, ObjectMapper json) {
        this.applyPayment = applyPayment;
        this.inbox = inbox;
        this.replies = replies;
        this.transaction = transaction;
        this.json = json;
    }

    @KafkaListener(topics = KafkaTopics.LOAN_COMMANDS, groupId = "${loan.kafka.commands.group:loan-service}")
    public void onMessage(String envelope) {
        handle(envelope);
    }

    /** Package-visible for tests and for the contract test's trigger. */
    void handle(String envelope) {
        Command command = parse(envelope);
        if (command.loanId() == null) {
            reject(command, Rejection.NOT_FOUND);
            return;
        }
        try {
            transaction.executeWithoutResult(status -> {
                if (!inbox.firstDelivery(command.commandId())) {
                    LOG.info("Command {} was already handled; skipping", command.commandId());
                    return;
                }
                PaymentApplication result = applyPayment.handle(new ApplyPayment.Command(
                        command.loanId(), new PaymentId(command.paymentId()), command.amount(), command.receivedOn()));
                replies.append(command.loanId().value(), APPLIED, appliedData(command, result));
            });
        } catch (DomainException e) {
            Rejection reason = reasonOf(e);
            LOG.info("Command {} rejected: {}", command.commandId(), e.getMessage());
            reject(command, reason);
        }
    }

    private void reject(Command command, Rejection reason) {
        transaction.executeWithoutResult(status -> {
            if (inbox.firstDelivery(command.commandId())) {
                replies.append(command.loanUuid(), REJECTED, rejectedData(command, reason));
            }
        });
    }

    private enum Rejection { LOAN_CLOSED, CURRENCY_MISMATCH, NOT_FOUND }

    private static Rejection reasonOf(DomainException e) {
        return switch (e) {
            case LoanNotFound x -> Rejection.NOT_FOUND;
            case CurrencyMismatch x -> Rejection.CURRENCY_MISMATCH;
            // A draft, paid-in-full or closed loan does not accept payments.
            case IllegalTransition x -> Rejection.LOAN_CLOSED;
            // The reply has no value for it; retrying cannot help, so it goes to the dead-letter topic.
            case InvalidAmount x -> throw new MalformedMessageException("Payment cannot be expressed as a rejection: "
                    + x.getMessage(), x);
        };
    }

    private record Command(UUID commandId, UUID sagaId, UUID paymentId, UUID loanUuid, LoanId loanId, Money amount,
                           LocalDate receivedOn) {
    }

    private Command parse(String envelope) {
        JsonNode data;
        try {
            JsonNode root = json.readTree(envelope);
            data = root == null ? null : root.get("data");
        } catch (JsonProcessingException e) {
            throw new MalformedMessageException("Command is not valid JSON", e);
        }
        if (data == null || !data.isObject()) {
            throw new MalformedMessageException("Command has no data object");
        }
        try {
            UUID loanUuid = uuid(data, "loanId");
            JsonNode amount = required(data, "amount");
            Money money = new Money(new BigDecimal(text(amount, "amount")),
                    Currency.getInstance(text(amount, "currency")));
            return new Command(uuid(data, "commandId"), uuid(data, "sagaId"), uuid(data, "paymentId"), loanUuid,
                    loanIdOrNull(loanUuid), money, LocalDate.parse(text(data, "receivedOn")));
        } catch (InvalidAmount e) {
            throw new MalformedMessageException("Command amount is invalid: " + e.getMessage(), e);
        } catch (IllegalArgumentException | java.time.format.DateTimeParseException e) {
            throw new MalformedMessageException("Command is malformed: " + e.getMessage(), e);
        }
    }

    /** A loan id that is not a v7 UUID cannot name a loan: the loan is "not found". */
    private static LoanId loanIdOrNull(UUID id) {
        try {
            return new LoanId(id);
        } catch (IllegalArgumentException e) {
            return null;
        }
    }

    private static JsonNode required(JsonNode node, String field) {
        JsonNode value = node.get(field);
        if (value == null || value.isNull()) {
            throw new MalformedMessageException("Command has no " + field);
        }
        return value;
    }

    private static String text(JsonNode node, String field) {
        JsonNode value = required(node, field);
        if (!value.isTextual()) {
            throw new MalformedMessageException("Command field " + field + " is not a string");
        }
        return value.asText();
    }

    private static UUID uuid(JsonNode node, String field) {
        return UUID.fromString(text(node, field));
    }

    private String appliedData(Command command, PaymentApplication result) {
        ObjectNode data = base(command);
        data.set("applied", money(result.applied()));
        data.set("excess", money(result.excess()));
        return data.toString();
    }

    private String rejectedData(Command command, Rejection reason) {
        ObjectNode data = base(command);
        data.put("reason", reason.name());
        return data.toString();
    }

    private ObjectNode base(Command command) {
        ObjectNode data = json.createObjectNode();
        data.put("commandId", command.commandId().toString());
        data.put("sagaId", command.sagaId().toString());
        data.put("paymentId", command.paymentId().toString());
        data.put("loanId", command.loanUuid().toString());
        return data;
    }

    private ObjectNode money(Money money) {
        ObjectNode node = json.createObjectNode();
        node.put("amount", money.amount().toPlainString());
        node.put("currency", money.currency().getCurrencyCode());
        return node;
    }
}
