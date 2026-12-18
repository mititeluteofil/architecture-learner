package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.transaction.support.TransactionOperations;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/**
 * Consumes {@code ApplyPaymentToLoan} commands from payments-service and answers on {@code loan.replies.v1}
 * through the outbox. It calls the same {@link ApplyPayment} port the HTTP endpoint used (ADR-0010).
 *
 * <p>Inbox insert, payment and reply are one transaction (ADR-0024). A domain error rolls that transaction back and
 * a second one records the inbox row and a rejection reply instead; {@link ConcurrentModification} is rethrown so
 * Kafka retries the message.
 */
public class LoanCommandListener {

    private static final Logger log = LoggerFactory.getLogger(LoanCommandListener.class);

    private final ApplyPayment applyPayment;
    private final CommandInbox inbox;
    private final ReplyOutbox replyOutbox;
    private final TransactionOperations transaction;
    private final ObjectMapper mapper;
    private final LoanReplies replies;
    private final Clock clock;

    public LoanCommandListener(ApplyPayment applyPayment, CommandInbox inbox, ReplyOutbox replyOutbox,
                               TransactionOperations transaction, ObjectMapper mapper, Clock clock) {
        this.applyPayment = applyPayment;
        this.inbox = inbox;
        this.replyOutbox = replyOutbox;
        this.transaction = transaction;
        this.mapper = mapper;
        this.replies = new LoanReplies(mapper);
        this.clock = clock;
    }

    @KafkaListener(topics = KafkaTopics.LOAN_COMMANDS, autoStartup = "${loan.consumer.enabled:true}")
    public void onCommand(ConsumerRecord<String, String> record) {
        Envelope envelope = Envelope.parse(mapper, record.value());
        if (!ApplyPaymentToLoanMessage.TYPE.equals(envelope.type())) {
            log.warn("Ignoring unknown command type {} (message {})", envelope.type(), envelope.id());
            return;
        }
        handle(ApplyPaymentToLoanMessage.from(envelope));
    }

    void handle(ApplyPaymentToLoanMessage command) {
        try {
            transaction.executeWithoutResult(status -> {
                if (!inbox.firstDelivery(command.messageId())) {
                    log.info("Command {} was already processed, skipping", command.messageId());
                    return;
                }
                PaymentApplication result = applyPayment.apply(toCommand(command));
                reply(command, LoanReplies.PAYMENT_APPLIED, replies.applied(command, result, LocalDate.now(clock)));
            });
        } catch (ConcurrentModification e) {
            throw e;
        } catch (DomainException e) {
            LoanReplies.Reason reason = reasonOf(e);
            log.info("Command {} rejected as {}: {}", command.messageId(), reason, e.getMessage());
            transaction.executeWithoutResult(status -> {
                if (inbox.firstDelivery(command.messageId())) {
                    reply(command, LoanReplies.PAYMENT_REJECTED, replies.rejected(command, reason));
                }
            });
        }
    }

    /** A loan id or amount that cannot exist in this loan service is a domain rejection, not a poison message. */
    private ApplyPayment.Command toCommand(ApplyPaymentToLoanMessage command) {
        LoanId loanId;
        try {
            loanId = new LoanId(UUID.fromString(command.loanId()));
        } catch (IllegalArgumentException e) {
            throw new LoanNotFound(command.loanId());
        }
        Money amount;
        try {
            amount = new Money(new BigDecimal(command.amount()), Currency.getInstance(command.currency()));
        } catch (IllegalArgumentException e) {
            throw new InvalidAmount("Unusable amount " + command.amount() + " " + command.currency());
        }
        return new ApplyPayment.Command(loanId, new PaymentId(command.paymentId()), amount);
    }

    private void reply(ApplyPaymentToLoanMessage command, String type, String dataJson) {
        replyOutbox.append(command.replyKey(), type, dataJson, replies.headers(type));
    }

    static LoanReplies.Reason reasonOf(DomainException e) {
        // Exhaustive: a new DomainException subtype does not compile until it is mapped.
        return switch (e) {
            case LoanNotFound x -> LoanReplies.Reason.NOT_FOUND;
            case IllegalTransition x -> LoanReplies.Reason.LOAN_CLOSED;
            case CurrencyMismatch x -> LoanReplies.Reason.CURRENCY_MISMATCH;
            case InvalidAmount x -> LoanReplies.Reason.CURRENCY_MISMATCH;
            case ConcurrentModification x -> throw x;
        };
    }
}
