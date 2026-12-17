package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore.OutboxMessage;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.ApplyPaymentToLoan;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentMessage;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.RefundRequested;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.math.BigDecimal;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** Outbox rows hold the data shapes of contracts/events/payments (ADR-0021), keyed by the loan (ADR-0020). */
class OutboxWriterTest {

    private static final Path SCHEMAS = Path.of(System.getProperty("basedir", "."))
            .resolve("../../contracts/events/payments").toAbsolutePath().normalize();
    private static final Currency EUR = Currency.getInstance("EUR");

    private final JdbcClient jdbc = PostgresSupport.jdbc();
    private final ObjectMapper mapper = new ObjectMapper();
    private final OutboxWriter writer = new OutboxWriter(jdbc, mapper,
            Clock.fixed(Instant.parse("2030-01-10T10:00:00Z"), java.time.ZoneOffset.UTC));

    @BeforeEach
    void clean() {
        jdbc.sql("DELETE FROM outbox").update();
    }

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    @Test
    void everyMessageTypeMatchesItsSchemaAndIsKeyedByTheLoan() throws Exception {
        LoanId loan = new LoanId(UUID.randomUUID());
        SagaId saga = SagaId.newId();
        PaymentId payment = PaymentId.newId();
        List<PaymentMessage> messages = List.of(
                new ApplyPaymentToLoan(saga, UUID.randomUUID(), payment, loan, eur("100.00"), LocalDate.of(2030, 1, 10)),
                new RefundRequested(RefundId.newId(), saga, payment, loan, eur("20.00"), RefundReason.EXCESS),
                new PaymentCompleted(payment, saga, loan, eur("100.00"), eur("80.00"), eur("20.00")),
                new PaymentRefunded(payment, saga, loan, eur("100.00"), RejectionReason.LOAN_CLOSED));
        messages.forEach(writer::publish);

        List<String> types = new ArrayList<>();
        var rows = jdbc.sql("SELECT aggregate_id, event_type, payload::text AS payload FROM outbox ORDER BY event_type")
                .query((rs, row) -> new String[] {rs.getString("aggregate_id"), rs.getString("event_type"),
                        rs.getString("payload")}).list();
        assertThat(rows).hasSize(4);
        var factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        for (String[] row : rows) {
            types.add(row[1]);
            assertThat(row[0]).isEqualTo(loan.toString());
            JsonNode data = mapper.readTree(row[2]);
            String file = row[1].substring(row[1].indexOf('.') + 1) + ".json";
            assertThat(factory.getSchema(Files.readString(SCHEMAS.resolve(file))).validate(data))
                    .as(row[1] + " " + row[2]).isEmpty();
        }
        assertThat(types).containsExactlyInAnyOrder("payments.ApplyPaymentToLoan.v1", "payments.RefundRequested.v1",
                "payments.PaymentCompleted.v1", "payments.PaymentRefunded.v1");
    }

    @Test
    void theRelayStoreHandsOutRowsInOrderAndCommitsWhatWasPublished() {
        LoanId loan = new LoanId(UUID.randomUUID());
        writer.publish(new RefundRequested(RefundId.newId(), SagaId.newId(), PaymentId.newId(), loan, eur("1.00"),
                RefundReason.EXCESS));
        var store = new JdbcOutboxStore(jdbc, PostgresSupport.transaction());
        List<OutboxMessage> seen = new ArrayList<>();

        store.relayBatch(10, (batch, outcomes) -> {
            seen.addAll(batch);
            batch.forEach(m -> outcomes.published(m.id()));
        });
        store.relayBatch(10, (batch, outcomes) -> seen.addAll(batch));

        assertThat(seen).hasSize(1);
        assertThat(jdbc.sql("SELECT count(*) FROM outbox WHERE published_at IS NOT NULL").query(Long.class).single())
                .isEqualTo(1L);
    }
}
