package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.util.backoff.BackOffExecution;

import java.io.File;
import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

class ReplyRoutingAndErrorHandlingTest {

    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final Currency EUR = Currency.getInstance("EUR");
    private static final File MESSAGES = new File("../../contracts/messages");

    private final EventEnvelopeSerializer envelopes = new EventEnvelopeSerializer(MAPPER);
    private final LoanReplies replies = new LoanReplies(MAPPER);
    private final ApplyPaymentToLoanMessage command = new ApplyPaymentToLoanMessage(UUID.randomUUID(),
        UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID().toString(), "150", "EUR",
        LocalDate.parse("2030-01-15"));

    @Test
    void repliesGoToTheRepliesTopicAndEventsToTheEventsTopic() throws Exception {
        var outbox = new InMemoryOutbox();
        UUID loan = UUID.randomUUID();
        Instant now = Instant.now();
        outbox.add(loan, "loan.PaymentApplied.v1", "{\"loanId\":\"" + loan + "\"}", now);
        outbox.add(loan, "loan.PaymentAppliedToLoan.v1", "{}", now.plusMillis(1));
        outbox.add(loan, "loan.PaymentRejectedByLoan.v1", "{}", now.plusMillis(2));
        outbox.add(loan, "loan.LoanPaidInFull.v1", "{\"loanId\":\"" + loan + "\"}", now.plusMillis(3));
        var kafka = new RecordingKafka();

        new OutboxRelay(outbox, envelopes, kafka.template, Duration.ofSeconds(5)).poll();

        List<String> topics = new ArrayList<>();
        for (ProducerRecord<String, String> record : kafka.sent) {
            topics.add(record.topic());
            assertThat(record.key()).isEqualTo(loan.toString());
        }
        assertThat(topics).containsExactly("loan.events.v1", "loan.replies.v1", "loan.replies.v1", "loan.events.v1");
    }

    @Test
    void replyEnvelopesValidateAgainstTheirSchemas() throws Exception {
        var result = new PaymentApplication(new PaymentId(UUID.randomUUID()), new Money(new BigDecimal("100"), EUR),
            new Money(new BigDecimal("50"), EUR), List.of());
        validate("loan.PaymentAppliedToLoan.v1", replies.applied(command, result, LocalDate.parse("2030-01-15")));
        for (LoanReplies.Reason reason : LoanReplies.Reason.values()) {
            validate("loan.PaymentRejectedByLoan.v1", replies.rejected(command, reason));
        }
    }

    private void validate(String type, String data) throws Exception {
        String json = envelopes.envelope(UUID.randomUUID(), type, UUID.randomUUID(),
            Instant.parse("2030-01-15T10:00:00.123456Z"), data);
        JsonNode schemaNode = MAPPER.readTree(new File(MESSAGES, type.substring("loan.".length()) + ".json"));
        var errors = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012).getSchema(schemaNode)
            .validate(MAPPER.readTree(json));
        assertThat(errors).as("%s: %s", type, errors).isEmpty();
    }

    @Test
    void failuresAreRetriedWithExponentialBackoffFromOneToThirtySecondsThenDeadLettered() {
        BackOffExecution execution = KafkaErrorHandling.backOff().start();

        List<Long> intervals = new ArrayList<>();
        for (long next = execution.nextBackOff(); next != BackOffExecution.STOP; next = execution.nextBackOff()) {
            intervals.add(next);
        }

        assertThat(intervals).containsExactly(1_000L, 2_000L, 4_000L, 8_000L, 16_000L);
        assertThat(KafkaErrorHandling.MAX_INTERVAL_MS).isEqualTo(30_000);
        assertThat(KafkaTopics.deadLetter("loan.commands.v1")).isEqualTo("loan.commands.v1.dlt");
    }

    @Test
    void malformedMessagesAreNotRetried() {
        DefaultErrorHandler handler = KafkaErrorHandling.errorHandler(new RecordingKafka().template);

        assertThat(handler.removeClassification(MalformedMessageException.class)).as("not retryable").isFalse();
    }
}
