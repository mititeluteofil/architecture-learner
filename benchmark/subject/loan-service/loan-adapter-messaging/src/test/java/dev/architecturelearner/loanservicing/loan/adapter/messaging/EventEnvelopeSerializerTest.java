package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.Test;

import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class EventEnvelopeSerializerTest {

    private final ObjectMapper json = new ObjectMapper();
    private final EventEnvelopeSerializer serializer = new EventEnvelopeSerializer(json);

    @Test
    void buildsACloudEventsStyleEnvelopeAroundTheStoredPayload() throws Exception {
        UUID loan = UUID.randomUUID();
        Outbox.Message message = FakeOutbox.message(loan, "loan.PaymentApplied.v1");

        JsonNode envelope = json.readTree(serializer.serialize(message));

        assertThat(envelope.fieldNames()).toIterable()
                .containsExactlyInAnyOrder("id", "type", "source", "subject", "time", "dataschema", "data");
        assertThat(envelope.get("id").asText()).isEqualTo(message.id().toString());
        assertThat(envelope.get("type").asText()).isEqualTo("loan.PaymentApplied.v1");
        assertThat(envelope.get("source").asText()).isEqualTo("/loan-service");
        assertThat(envelope.get("subject").asText()).isEqualTo(loan.toString());
        assertThat(envelope.get("time").asText()).isEqualTo("2026-03-01T10:00:00.123456Z");
        assertThat(envelope.get("dataschema").asText()).endsWith("/contracts/events/loan/PaymentApplied.v1.json");
        assertThat(envelope.get("data").get("loanId").asText()).isEqualTo(loan.toString());
    }

    @Test
    void theIdIsTheOutboxRowIdSoADuplicateSendCarriesTheSameId() throws Exception {
        Outbox.Message message = FakeOutbox.message(UUID.randomUUID(), "loan.LoanActivated.v1");

        String first = serializer.serialize(message);
        String second = serializer.serialize(message);

        assertThat(second).isEqualTo(first);
        assertThat(json.readTree(first).get("id").asText()).isEqualTo(message.id().toString());
    }

    @Test
    void aPayloadThatIsNotJsonIsRejected() {
        Outbox.Message broken = new Outbox.Message(UUID.randomUUID(), "Loan", UUID.randomUUID(),
                "loan.LoanActivated.v1", "{not json", java.time.Instant.now());

        assertThatThrownBy(() -> serializer.serialize(broken)).isInstanceOf(IllegalStateException.class);
    }
}
