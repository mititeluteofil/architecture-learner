package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.RecordLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentFailed;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.event.RefundIssued;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.transaction.support.TransactionOperations;
import org.springframework.util.backoff.BackOffExecution;

import java.io.File;
import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class PaymentsMessagingTest {

    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Instant NOW = Instant.parse("2030-01-15T10:00:00.123456Z");
    private static final LocalDate DAY = LocalDate.parse("2030-01-15");
    private static final File CONTRACTS = new File("../../contracts");

    private final PaymentsEnvelopes envelopes = new PaymentsEnvelopes(MAPPER);
    private final LoanId loan = new LoanId(UUID.randomUUID());
    private final PaymentId payment = PaymentId.newId();

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private void assertValid(String json, String schemaPath) throws Exception {
        JsonNode envelope = MAPPER.readTree(json);
        assertThat(envelope.get("dataschema").asText()).isEqualTo("contracts/" + schemaPath);
        JsonNode schema = MAPPER.readTree(new File(CONTRACTS, schemaPath));
        var errors = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012).getSchema(schema)
            .validate(envelope);
        assertThat(errors).as("%s: %s", schemaPath, errors).isEmpty();
    }

    // ---- what payments-service sends -----------------------------------------------------------------------

    @Test
    void theCommandEnvelopeUsesTheCommandIdAsItsIdAndMatchesItsSchema() throws Exception {
        var command = new SagaMessages.ApplyPaymentToLoan(SagaId.newId(), CommandId.newId(), payment, loan,
            eur("150.00"), DAY);

        var outgoing = envelopes.applyPaymentToLoan(command, NOW);

        assertThat(outgoing.topic()).isEqualTo("loan.commands.v1");
        assertThat(outgoing.key()).isEqualTo(loan.toString());
        assertThat(MAPPER.readTree(outgoing.envelopeJson()).get("id").asText())
            .isEqualTo(command.commandId().toString());
        assertValid(outgoing.envelopeJson(), "messages/ApplyPaymentToLoan.v1.json");
        assertThat(envelopes.applyPaymentToLoan(command, NOW.plusSeconds(300)).envelopeJson().contains(
            command.commandId().toString())).as("a resend keeps the id").isTrue();
    }

    @Test
    void everyPaymentEventMatchesItsSchemaAndGoesToThePaymentEventsTopic() throws Exception {
        List<PaymentEvent> events = List.of(
            new PaymentCompleted(payment, loan, eur("150"), eur("100"), eur("50"), DAY),
            new PaymentRefunded(payment, loan, eur("150"), RejectionReason.LOAN_CLOSED, DAY),
            new RefundIssued(payment, loan, RefundId.newId(), eur("50"), RefundCause.EXCESS, DAY),
            new PaymentFailed(payment, loan, "no reply", DAY));

        for (PaymentEvent event : events) {
            var outgoing = envelopes.event(event, UUID.randomUUID(), NOW);

            assertThat(outgoing.topic()).isEqualTo("payment.events.v1");
            assertThat(outgoing.key()).isEqualTo(loan.toString());
            assertThat(outgoing.type()).isEqualTo("payment." + event.getClass().getSimpleName() + ".v1");
            assertValid(outgoing.envelopeJson(), "events/payment/" + event.getClass().getSimpleName() + ".v1.json");
        }
        assertThat(new File(CONTRACTS, "events/payment").list()).hasSize(events.size());
    }

    @Test
    void theRelaySendsEachRowToItsOwnTopicWithItsKey() {
        var outbox = new InMemoryOutbox();
        var kafka = new RecordingKafka();
        var command = new SagaMessages.ApplyPaymentToLoan(SagaId.newId(), CommandId.newId(), payment, loan,
            eur("10"), DAY);
        outbox.add(envelopes.applyPaymentToLoan(command, NOW), NOW);
        outbox.add(envelopes.event(new PaymentFailed(payment, loan, "x", DAY), UUID.randomUUID(), NOW),
            NOW.plusMillis(1));

        new OutboxRelay(outbox, kafka.template, Duration.ofSeconds(5)).poll();

        assertThat(kafka.sent).extracting(r -> r.topic()).containsExactly("loan.commands.v1", "payment.events.v1");
        assertThat(kafka.sent).allSatisfy(r -> assertThat(r.key()).isEqualTo(loan.toString()));
        assertThat(outbox.rows).allSatisfy(row -> assertThat(row.publishedAt).isNotNull());
    }

    // ---- what payments-service receives --------------------------------------------------------------------

    private final Set<UUID> inbox = new HashSet<>();
    private final List<HandleLoanReply.Reply> replies = new ArrayList<>();
    private final List<RecordLoanEvent.Notice> notices = new ArrayList<>();
    private final LoanReplyListener replyListener = new LoanReplyListener(replies::add, inbox::add,
        TransactionOperations.withoutTransaction(), MAPPER);
    private final LoanEventListener eventListener = new LoanEventListener(notices::add, inbox::add,
        TransactionOperations.withoutTransaction(), MAPPER);

    private String reply(UUID id, String type, String data) {
        return """
            {"id":"%s","type":"%s","source":"/loan-service","subject":"%s","time":"2030-01-15T10:00:00Z",
             "dataschema":"x","data":%s}
            """.formatted(id, type, loan, data);
    }

    private ConsumerRecord<String, String> record(String topic, String value) {
        return new ConsumerRecord<>(topic, 0, 0, loan.toString(), value);
    }

    @Test
    void anAppliedReplyIsHandedToTheSagaOnceEvenIfDeliveredTwice() {
        UUID saga = UUID.randomUUID();
        UUID command = UUID.randomUUID();
        UUID messageId = UUID.randomUUID();
        String json = reply(messageId, "loan.PaymentAppliedToLoan.v1", """
            {"sagaId":"%s","commandId":"%s","paymentId":"%s","loanId":"%s",
             "applied":{"amount":"100","currency":"EUR"},"excess":{"amount":"50","currency":"EUR"},"on":"2030-01-15"}
            """.formatted(saga, command, payment, loan));

        replyListener.onReply(record("loan.replies.v1", json));
        replyListener.onReply(record("loan.replies.v1", json));

        assertThat(replies).singleElement().isEqualTo(new HandleLoanReply.Applied(new SagaId(saga),
            new CommandId(command), eur("100"), eur("50")));
    }

    @Test
    void aRejectedReplyCarriesItsReason() {
        UUID saga = UUID.randomUUID();
        UUID command = UUID.randomUUID();

        replyListener.onReply(record("loan.replies.v1", reply(UUID.randomUUID(), "loan.PaymentRejectedByLoan.v1",
            "{\"sagaId\":\"%s\",\"commandId\":\"%s\",\"paymentId\":\"%s\",\"loanId\":\"%s\",\"reason\":\"NOT_FOUND\"}"
                .formatted(saga, command, payment, loan))));

        assertThat(replies).singleElement().isEqualTo(new HandleLoanReply.Rejected(new SagaId(saga),
            new CommandId(command), RejectionReason.NOT_FOUND));
    }

    @Test
    void aReplyThatCannotBeReadIsMalformedAndLeavesNoInboxRow() {
        assertThatThrownBy(() -> replyListener.onReply(record("loan.replies.v1", "{nope")))
            .isInstanceOf(MalformedMessageException.class);
        assertThatThrownBy(() -> replyListener.onReply(record("loan.replies.v1", reply(UUID.randomUUID(),
            "loan.PaymentRejectedByLoan.v1", "{\"sagaId\":\"" + UUID.randomUUID() + "\"}"))))
            .isInstanceOf(MalformedMessageException.class);
        assertThatThrownBy(() -> replyListener.onReply(record("loan.replies.v1", reply(UUID.randomUUID(),
            "loan.PaymentRejectedByLoan.v1", "{\"sagaId\":\"%s\",\"commandId\":\"%s\",\"reason\":\"WHATEVER\"}"
                .formatted(UUID.randomUUID(), UUID.randomUUID())))))
            .isInstanceOf(MalformedMessageException.class);

        replyListener.onReply(record("loan.replies.v1", reply(UUID.randomUUID(), "loan.Other.v1", "{}")));

        assertThat(replies).isEmpty();
        assertThat(inbox).isEmpty();
    }

    @Test
    void loanEventsFillTheViewWithCurrencyAndStateAndNothingElse() {
        eventListener.onEvent(record("loan.events.v1", reply(UUID.randomUUID(), "loan.LoanOriginated.v1",
            "{\"loanId\":\"%s\",\"principal\":{\"amount\":\"1000\",\"currency\":\"USD\"}}".formatted(loan))));
        eventListener.onEvent(record("loan.events.v1", reply(UUID.randomUUID(), "loan.LoanActivated.v1",
            "{\"loanId\":\"%s\",\"on\":\"2030-01-15\"}".formatted(loan))));
        eventListener.onEvent(record("loan.events.v1", reply(UUID.randomUUID(), "loan.PaymentApplied.v1",
            "{\"loanId\":\"%s\"}".formatted(loan))));

        assertThat(notices).hasSize(2);
        assertThat(notices.get(0).currency()).isEqualTo("USD");
        assertThat(notices.get(0).state()).isEqualTo("DRAFT");
        assertThat(notices.get(1).currency()).isNull();
        assertThat(notices.get(1).state()).isEqualTo("ACTIVE");
        assertThat(notices.get(1).loanId()).isEqualTo(loan);
        assertThat(notices.get(1).at()).isEqualTo(Instant.parse("2030-01-15T10:00:00Z"));
    }

    @Test
    void everyLoanEventTypeLeadsToTheStateTheLoanIsIn() {
        assertThat(LoanEventListener.STATE_AFTER).containsOnlyKeys("loan.LoanOriginated.v1", "loan.LoanActivated.v1",
            "loan.LoanDelinquent.v1", "loan.LoanCured.v1", "loan.LoanPaidInFull.v1", "loan.LoanClosed.v1");
    }

    // ---- error handling ------------------------------------------------------------------------------------

    @Test
    void failuresAreRetriedWithExponentialBackoffFromOneToThirtySecondsThenDeadLettered() {
        BackOffExecution execution = KafkaErrorHandling.backOff().start();
        List<Long> intervals = new ArrayList<>();
        for (long next = execution.nextBackOff(); next != BackOffExecution.STOP; next = execution.nextBackOff()) {
            intervals.add(next);
        }

        assertThat(intervals).containsExactly(1_000L, 2_000L, 4_000L, 8_000L, 16_000L);
        assertThat(KafkaErrorHandling.MAX_INTERVAL_MS).isEqualTo(30_000);
        assertThat(KafkaTopics.deadLetter("loan.replies.v1")).isEqualTo("loan.replies.v1.dlt");
        assertThat(KafkaErrorHandling.errorHandler(new RecordingKafka().template)
            .removeClassification(MalformedMessageException.class)).as("not retryable").isFalse();
    }
}
