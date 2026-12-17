package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchema;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.Test;

import java.io.File;
import java.math.BigDecimal;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** Every event's envelope, as the relay builds it, validates against its schema in contracts/events/loan. */
class EventEnvelopeSchemaTest {

    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final File SCHEMAS = new File("../../contracts/events/loan");
    private static final Currency EUR = Currency.getInstance("EUR");
    private static final LocalDate DAY = LocalDate.of(2030, 1, 15);

    private final EventEnvelopeSerializer serializer = new EventEnvelopeSerializer(MAPPER);
    private final LoanId loan = LoanId.newId();

    private List<LoanEvent> everyEvent() {
        return List.of(
            new LoanOriginated(loan, new BorrowerId(UUID.randomUUID()), new Money(new BigDecimal("1000.50"), EUR),
                new InterestRate(new BigDecimal("6.5")), new Term(12), DAY),
            new LoanActivated(loan, DAY),
            new PaymentApplied(loan, new PaymentId(UUID.randomUUID()), new Money(new BigDecimal("100"), EUR),
                new Money(BigDecimal.ZERO, EUR), DAY),
            new LoanDelinquent(loan, DAY, 31),
            new LoanCured(loan, DAY),
            new LoanPaidInFull(loan, DAY),
            new LoanClosed(loan, DAY));
    }

    private JsonNode envelopeOf(LoanEvent event) throws Exception {
        String json = serializer.envelope(UUID.randomUUID(), serializer.eventType(event), event.loanId().value(),
            Instant.parse("2030-01-15T10:00:00.123456Z"), serializer.data(event));
        return MAPPER.readTree(json);
    }

    private JsonSchema schemaFor(LoanEvent event) throws Exception {
        File file = new File(SCHEMAS, event.getClass().getSimpleName() + ".v1.json");
        assertThat(file).as("schema for %s", event.getClass().getSimpleName()).exists();
        return JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012).getSchema(MAPPER.readTree(file));
    }

    @Test
    void thereIsOneSchemaPerEventType() {
        assertThat(SCHEMAS.list((dir, name) -> name.endsWith(".json"))).hasSize(everyEvent().size());
    }

    @Test
    void everyEnvelopeValidatesAgainstItsSchema() throws Exception {
        for (LoanEvent event : everyEvent()) {
            var errors = schemaFor(event).validate(envelopeOf(event));
            assertThat(errors).as("%s: %s", event.getClass().getSimpleName(), errors).isEmpty();
        }
    }

    @Test
    void anEnvelopeWithTheWrongTypeOrAMissingFieldIsRejected() throws Exception {
        LoanEvent event = everyEvent().get(2);
        JsonSchema schema = schemaFor(event);

        var wrongType = (com.fasterxml.jackson.databind.node.ObjectNode) envelopeOf(event);
        wrongType.put("type", "loan.LoanActivated.v1");
        assertThat(schema.validate(wrongType)).isNotEmpty();

        var missing = (com.fasterxml.jackson.databind.node.ObjectNode) envelopeOf(event);
        ((com.fasterxml.jackson.databind.node.ObjectNode) missing.get("data")).remove("paymentId");
        assertThat(schema.validate(missing)).isNotEmpty();
    }

    @Test
    void envelopeCarriesTheCloudEventsAttributes() throws Exception {
        LoanEvent event = everyEvent().get(1);
        JsonNode envelope = envelopeOf(event);

        assertThat(envelope.fieldNames()).toIterable()
            .containsExactlyInAnyOrder("id", "type", "source", "subject", "time", "dataschema", "data");
        assertThat(envelope.get("type").asText()).isEqualTo("loan.LoanActivated.v1");
        assertThat(envelope.get("subject").asText()).isEqualTo(loan.toString());
    }
}
