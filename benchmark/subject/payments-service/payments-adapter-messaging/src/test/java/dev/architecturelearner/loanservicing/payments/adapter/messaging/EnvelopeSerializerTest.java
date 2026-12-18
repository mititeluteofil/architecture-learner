package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.Test;

import java.time.Instant;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0021: the CloudEvents-style envelope, with the {@code dataschema} of the kind of message on the topic. */
class EnvelopeSerializerTest {

    private final ObjectMapper json = new ObjectMapper();
    private final EnvelopeSerializer serializer = new EnvelopeSerializer(json);

    private JsonNode envelopeOf(String type, String topic, UUID aggregate) throws Exception {
        var message = new Outbox.Message(UUID.randomUUID(), "Loan", aggregate, type, "{\"loanId\":\"" + aggregate + "\"}",
                Instant.parse("2026-03-01T10:00:00.123456Z"), topic, aggregate.toString());
        return json.readTree(serializer.serialize(message));
    }

    @Test
    void theEnvelopeCarriesTheOutboxIdTheSourceTheSubjectAndTheStoredData() throws Exception {
        UUID loan = UUID.randomUUID();

        JsonNode envelope = envelopeOf("loan.ApplyPaymentToLoan.v1", "loan.commands.v1", loan);

        assertThat(envelope.fieldNames()).toIterable()
                .containsExactlyInAnyOrder("id", "type", "source", "subject", "time", "dataschema", "data");
        assertThat(envelope.get("source").asText()).isEqualTo("/payments-service");
        assertThat(envelope.get("type").asText()).isEqualTo("loan.ApplyPaymentToLoan.v1");
        assertThat(envelope.get("subject").asText()).isEqualTo(loan.toString());
        assertThat(envelope.get("time").asText()).isEqualTo("2026-03-01T10:00:00.123456Z");
        assertThat(envelope.get("data").get("loanId").asText()).isEqualTo(loan.toString());
    }

    @Test
    void theDataSchemaFollowsTheKindOfTopic() throws Exception {
        UUID id = UUID.randomUUID();

        assertThat(envelopeOf("loan.ApplyPaymentToLoan.v1", "loan.commands.v1", id).get("dataschema").asText())
                .isEqualTo("https://architecturelearner.dev/contracts/commands/loan/ApplyPaymentToLoan.v1.json");
        assertThat(envelopeOf("payment.PaymentCompleted.v1", "payment.events.v1", id).get("dataschema").asText())
                .isEqualTo("https://architecturelearner.dev/contracts/events/payment/PaymentCompleted.v1.json");
    }

    @Test
    void theSameMessageSerializesToTheSameEnvelopeIdSoADuplicateSendIsRecognisable() throws Exception {
        var message = new Outbox.Message(UUID.randomUUID(), "Loan", UUID.randomUUID(), "loan.ApplyPaymentToLoan.v1",
                "{}", Instant.parse("2026-03-01T10:00:00Z"), "loan.commands.v1", "k");

        assertThat(serializer.serialize(message)).isEqualTo(serializer.serialize(message));
        assertThat(json.readTree(serializer.serialize(message)).get("id").asText())
                .isEqualTo(message.id().toString());
    }
}
