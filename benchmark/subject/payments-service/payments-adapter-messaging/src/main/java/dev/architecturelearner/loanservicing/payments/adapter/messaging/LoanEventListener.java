package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.RecordLoanEvent;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.transaction.support.TransactionOperations;

import java.util.Map;

/**
 * Consumes {@code loan.events.v1} only to fill the local loan view with currency and state (ADR-0022). Nothing here
 * ever starts a saga or sends a command.
 */
public class LoanEventListener {

    private static final Logger log = LoggerFactory.getLogger(LoanEventListener.class);

    /** Event type to the loan state it leads to; events that do not change the state are not listed. */
    static final Map<String, String> STATE_AFTER = Map.of(
        "loan.LoanOriginated.v1", "DRAFT",
        "loan.LoanActivated.v1", "ACTIVE",
        "loan.LoanDelinquent.v1", "DELINQUENT",
        "loan.LoanCured.v1", "ACTIVE",
        "loan.LoanPaidInFull.v1", "PAID_IN_FULL",
        "loan.LoanClosed.v1", "CLOSED");

    private final RecordLoanEvent handler;
    private final PaymentsInbox inbox;
    private final TransactionOperations transaction;
    private final ObjectMapper mapper;

    public LoanEventListener(RecordLoanEvent handler, PaymentsInbox inbox, TransactionOperations transaction,
                             ObjectMapper mapper) {
        this.handler = handler;
        this.inbox = inbox;
        this.transaction = transaction;
        this.mapper = mapper;
    }

    @KafkaListener(topics = KafkaTopics.LOAN_EVENTS, autoStartup = "${payments.consumer.enabled:true}")
    public void onEvent(ConsumerRecord<String, String> record) {
        Envelope envelope = Envelope.parse(mapper, record.value());
        String state = STATE_AFTER.get(envelope.type());
        if (state == null) {
            return;
        }
        String currency = null;
        if (envelope.data().has("principal") && envelope.data().get("principal").hasNonNull("currency")) {
            currency = envelope.data().get("principal").get("currency").asText();
        }
        var notice = new RecordLoanEvent.Notice(new LoanId(envelope.uuid("loanId")), currency, state, envelope.time());
        transaction.executeWithoutResult(status -> {
            if (inbox.firstDelivery(envelope.id())) {
                handler.record(notice);
            } else {
                log.debug("Loan event {} was already processed, skipping", envelope.id());
            }
        });
    }
}
