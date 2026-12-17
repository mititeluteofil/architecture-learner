package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchema;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Clock;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.List;
import java.util.Set;
import java.util.TreeSet;

import static org.assertj.core.api.Assertions.assertThat;

class OutboxWriterTest {

    static final Path SCHEMAS = Path.of(System.getProperty("basedir", "."))
            .resolve("../../contracts/events/loan").toAbsolutePath().normalize();

    private final JdbcClient jdbc = PostgresSupport.jdbc();
    private final ObjectMapper mapper = new ObjectMapper();
    private final OutboxWriter writer = new OutboxWriter(jdbc, mapper,
            Clock.fixed(Instant.parse("2024-05-01T10:00:00Z"), ZoneOffset.UTC));

    @BeforeEach
    void emptyOutbox() {
        jdbc.sql("TRUNCATE outbox").update();
    }

    private record Row(String type, String payload, String aggregateId, Instant occurredAt) {}

    private List<Row> rows() {
        return jdbc.sql("SELECT event_type, payload::text AS payload, aggregate_id::text AS aggregate_id, occurred_at "
                        + "FROM outbox ORDER BY occurred_at")
                .query((rs, i) -> new Row(rs.getString("event_type"), rs.getString("payload"),
                        rs.getString("aggregate_id"), rs.getTimestamp("occurred_at").toInstant())).list();
    }

    private List<LoanEvent> allEventTypes() {
        List<LoanEvent> events = new ArrayList<>();
        // originated, activated, delinquent
        Loan delinquent = LoanFixtures.delinquent();
        events.addAll(delinquent.pullEvents());
        // delinquent, cured, payment applied
        events.addAll(LoanFixtures.cured().pullEvents());
        // payment applied, paid in full, closed
        events.addAll(LoanFixtures.closed().pullEvents());
        return events;
    }

    @Test
    void everyEventTypeMatchesItsSchema() throws IOException {
        List<LoanEvent> events = allEventTypes();
        writer.publish(events);

        JsonSchemaFactory factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        Set<String> seen = new TreeSet<>();
        for (Row row : rows()) {
            String name = row.type().replaceFirst("^loan\\.", "").replaceFirst("\\.v1$", "");
            Path file = SCHEMAS.resolve(name + ".v1.json");
            assertThat(file).as("schema for " + row.type()).exists();
            JsonSchema schema = factory.getSchema(Files.readString(file));
            JsonNode data = mapper.readTree(row.payload());
            assertThat(schema.validate(data)).as(row.type() + " " + row.payload()).isEmpty();
            seen.add(row.type());
        }
        assertThat(seen).containsExactly("loan.LoanActivated.v1", "loan.LoanClosed.v1", "loan.LoanCured.v1",
                "loan.LoanDelinquent.v1", "loan.LoanOriginated.v1", "loan.LoanPaidInFull.v1",
                "loan.PaymentApplied.v1");
    }

    @Test
    void aSchemaRejectsAnInvalidPayload() throws IOException {
        JsonSchema schema = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012)
                .getSchema(Files.readString(SCHEMAS.resolve("PaymentApplied.v1.json")));
        assertThat(schema.validate(mapper.readTree("{\"loanId\":\"x\",\"unexpected\":1}"))).isNotEmpty();
    }

    @Test
    void eventsOfOneSaveKeepTheirOrderWithDistinctTimestamps() {
        Loan loan = LoanFixtures.paidInFull();
        List<LoanEvent> events = loan.pullEvents();
        assertThat(events).hasSize(4); // originated, activated, payment applied, paid in full
        writer.publish(events);

        List<Row> rows = rows();
        assertThat(rows).extracting(Row::type).containsExactly("loan.LoanOriginated.v1", "loan.LoanActivated.v1",
                "loan.PaymentApplied.v1", "loan.LoanPaidInFull.v1");
        assertThat(rows).extracting(Row::occurredAt).doesNotHaveDuplicates().isSorted();
        assertThat(rows).extracting(Row::aggregateId).containsOnly(loan.id().toString());
    }
}
