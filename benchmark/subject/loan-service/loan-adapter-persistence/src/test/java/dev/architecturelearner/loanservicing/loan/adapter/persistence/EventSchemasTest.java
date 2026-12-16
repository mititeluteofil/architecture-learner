package dev.architecturelearner.loanservicing.loan.adapter.persistence;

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
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.LocalDate;
import java.util.List;
import java.util.UUID;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0021: every event the outbox writer produces is valid against its JSON Schema in {@code contracts/events}. */
class EventSchemasTest {

    private static final Path SCHEMAS = Path.of("../../contracts/events/loan");
    private static final ObjectMapper JSON = new ObjectMapper();

    private final PostgresFixture db = new PostgresFixture();

    @BeforeEach
    void clean() {
        db.clean();
    }

    private static List<LoanEvent> oneOfEach() {
        LoanId id = LoanId.newId();
        LocalDate on = LocalDate.of(2025, 3, 1);
        return List.of(
                new LoanOriginated(id, new BorrowerId(UUID.randomUUID()), Loans.eur("1200.00"),
                        new InterestRate(new BigDecimal("6.5")), new Term(12)),
                new LoanActivated(id, on),
                new PaymentApplied(id, Loans.paymentId(), Loans.eur("100.00"), Loans.eur("0.00"), on),
                new LoanDelinquent(id, 45, on),
                new LoanCured(id, on),
                new LoanPaidInFull(id, on),
                new LoanClosed(id, on));
    }

    @Test
    void everyEventTypeHasASchemaAndItsPayloadValidates() throws Exception {
        db.inTx(() -> db.outboxWriter.publish(oneOfEach()));
        var rows = db.jdbc.sql("SELECT event_type, CAST(payload AS text) AS payload FROM outbox")
                .query((rs, n) -> new String[]{rs.getString("event_type"), rs.getString("payload")}).list();
        assertThat(rows).hasSize(7);

        JsonSchemaFactory factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        for (String[] row : rows) {
            // loan.PaymentApplied.v1 -> PaymentApplied.v1.json
            String file = row[0].substring(row[0].indexOf('.') + 1) + ".json";
            Path schemaFile = SCHEMAS.resolve(file);
            assertThat(schemaFile).as("schema for " + row[0]).exists();
            JsonSchema schema = factory.getSchema(JSON.readTree(schemaFile.toFile()));
            var errors = schema.validate(JSON.readTree(row[1]));
            assertThat(errors).as(row[0] + " " + row[1]).isEmpty();
        }
    }

    @Test
    void theSchemasRejectWhatTheyShould() throws Exception {
        JsonSchemaFactory factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        JsonSchema schema = factory.getSchema(JSON.readTree(SCHEMAS.resolve("PaymentApplied.v1.json").toFile()));
        String loanId = LoanId.newId().toString();
        String valid = """
                {"loanId":"%s","paymentId":"%s","applied":{"amount":"1.00","currency":"EUR"},
                 "excess":{"amount":"0.00","currency":"EUR"},"on":"2025-03-01"}""".formatted(loanId, UUID.randomUUID());

        assertThat(schema.validate(JSON.readTree(valid))).isEmpty();
        // amounts are strings, never numbers
        JsonNode numeric = JSON.readTree(valid.replace("\"1.00\"", "1.00"));
        assertThat(schema.validate(numeric)).isNotEmpty();
        // unknown fields are refused
        assertThat(schema.validate(JSON.readTree(valid.replace("{\"loanId\"", "{\"extra\":1,\"loanId\"")))).isNotEmpty();
    }

    @Test
    void thereIsNoSchemaWithoutAnEvent() throws Exception {
        try (Stream<Path> files = Files.list(SCHEMAS)) {
            assertThat(files.map(p -> p.getFileName().toString()).toList()).containsExactlyInAnyOrder(
                    "LoanOriginated.v1.json", "LoanActivated.v1.json", "PaymentApplied.v1.json",
                    "LoanDelinquent.v1.json", "LoanCured.v1.json", "LoanPaidInFull.v1.json", "LoanClosed.v1.json");
        }
    }
}
