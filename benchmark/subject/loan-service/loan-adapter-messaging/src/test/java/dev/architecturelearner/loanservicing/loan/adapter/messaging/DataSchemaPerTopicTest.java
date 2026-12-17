package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.Test;

import java.time.Instant;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0021 and ADR-0023: the {@code dataschema} points at the folder of the kind of message the topic carries. */
class DataSchemaPerTopicTest {

    private final EventEnvelopeSerializer serializer = new EventEnvelopeSerializer(new ObjectMapper());

    private String dataSchemaOf(String type, String topic) throws Exception {
        Outbox.Message message = new Outbox.Message(UUID.randomUUID(), "Loan", UUID.randomUUID(), type, "{}",
                Instant.parse("2026-03-01T10:00:00Z"), topic);
        return new ObjectMapper().readTree(serializer.serialize(message)).get("dataschema").asText();
    }

    @Test
    void eventsRepliesAndCommandsEachHaveTheirOwnFolder() throws Exception {
        assertThat(dataSchemaOf("loan.PaymentApplied.v1", KafkaTopics.LOAN_EVENTS))
                .isEqualTo("https://architecturelearner.dev/contracts/events/loan/PaymentApplied.v1.json");
        assertThat(dataSchemaOf("loan.PaymentAppliedToLoan.v1", KafkaTopics.LOAN_REPLIES))
                .isEqualTo("https://architecturelearner.dev/contracts/replies/loan/PaymentAppliedToLoan.v1.json");
        assertThat(dataSchemaOf("loan.ApplyPaymentToLoan.v1", KafkaTopics.LOAN_COMMANDS))
                .isEqualTo("https://architecturelearner.dev/contracts/commands/loan/ApplyPaymentToLoan.v1.json");
    }

    @Test
    void aMessageWithoutATopicIsAnEventOnTheLoanEventsTopic() {
        Outbox.Message legacy = FakeOutbox.message(UUID.randomUUID(), "loan.LoanActivated.v1");

        assertThat(legacy.topic()).isEqualTo(KafkaTopics.LOAN_EVENTS);
    }
}
