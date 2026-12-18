package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore.OutboxMessage;
import org.junit.jupiter.api.Test;

import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Instant;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

class EventEnvelopeSerializerTest {

    private final ObjectMapper mapper = new ObjectMapper();
    private final EventEnvelopeSerializer serializer = new EventEnvelopeSerializer(mapper);

    private final UUID rowId = UUID.randomUUID();
    private final UUID loanId = UUID.randomUUID();
    private final OutboxMessage message = new OutboxMessage(rowId, "loan", loanId, "loan.LoanActivated.v1",
            "{\"loanId\":\"" + loanId + "\",\"on\":\"2024-01-01\"}", Instant.parse("2024-05-01T10:00:00.000123Z"), 0);

    @Test
    void theEnvelopeHasExactlyTheCloudEventsAttributes() throws Exception {
        JsonNode envelope = mapper.readTree(serializer.serialize(message));

        assertThat(envelope.fieldNames()).toIterable()
                .containsExactlyInAnyOrder("id", "type", "source", "subject", "time", "dataschema", "data");
        assertThat(envelope.get("id").asText()).isEqualTo(rowId.toString());
        assertThat(envelope.get("type").asText()).isEqualTo("loan.LoanActivated.v1");
        assertThat(envelope.get("source").asText()).isEqualTo("/loan-service");
        assertThat(envelope.get("subject").asText()).isEqualTo(loanId.toString());
        assertThat(Instant.parse(envelope.get("time").asText())).isEqualTo(message.occurredAt());
        assertThat(envelope.get("dataschema").asText()).endsWith("/LoanActivated.v1.json");
        assertThat(envelope.get("data").get("on").asText()).isEqualTo("2024-01-01");
    }

    @Test
    void theDataSchemaNamesTheSchemaFileOfTheType() {
        assertThat(EventEnvelopeSerializer.schemaFile("loan.PaymentApplied.v1")).isEqualTo("PaymentApplied.v1.json");
    }

    @Test
    void theEnvelopeIdentifiesARedeliveryByTheSameId() {
        assertThat(serializer.serialize(message)).isEqualTo(serializer.serialize(message));
    }

    @Test
    void theDataSchemaFileExistsAndAcceptsTheData() throws Exception {
        Path schemas = Path.of(System.getProperty("basedir", ".")).resolve("../../contracts/events/loan").normalize();
        Path file = schemas.resolve(EventEnvelopeSerializer.schemaFile(message.eventType()));
        JsonNode envelope = mapper.readTree(serializer.serialize(message));
        var schema = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012).getSchema(Files.readString(file));
        assertThat(schema.validate(envelope.get("data"))).isEmpty();
    }
}
