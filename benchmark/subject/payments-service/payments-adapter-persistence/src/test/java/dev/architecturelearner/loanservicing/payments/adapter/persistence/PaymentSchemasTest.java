package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchema;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0021: everything payments-service writes to the outbox is valid against its JSON Schema in {@code contracts}. */
class PaymentSchemasTest {

    private static final Path CONTRACTS = Path.of("../../contracts");
    private static final ObjectMapper JSON = new ObjectMapper();

    /** Event type to the folder its schema is in. */
    private static final Map<String, String> FOLDER = Map.of(
            "loan.ApplyPaymentToLoan.v1", "commands/loan/ApplyPaymentToLoan.v1.json",
            "payment.PaymentCompleted.v1", "events/payment/PaymentCompleted.v1.json",
            "payment.PaymentRefunded.v1", "events/payment/PaymentRefunded.v1.json",
            "payment.RefundIssued.v1", "events/payment/RefundIssued.v1.json");

    private final PostgresFixture db = new PostgresFixture();

    @BeforeEach
    void clean() {
        db.clean();
    }

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), Currency.getInstance("EUR"));
    }

    @Test
    void everyMessageTypeHasASchemaAndItsPayloadValidates() throws Exception {
        Payment payment = Payment.receive(UUID.randomUUID(), eur("100.00"), LocalDate.parse("2026-03-01"));
        db.inTx(() -> {
            db.messages.applyPaymentToLoan(UUID.randomUUID(), UUID.randomUUID(), payment);
            db.messages.paymentCompleted(payment, eur("80.00"), eur("20.00"));
            db.messages.paymentRefunded(payment, eur("100.00"), RejectionReason.LOAN_CLOSED);
            db.messages.refundIssued(UUID.randomUUID(), payment, eur("20.00"));
        });
        var rows = db.jdbc.sql("SELECT event_type, CAST(payload AS text) AS payload FROM outbox")
                .query((rs, n) -> new String[]{rs.getString("event_type"), rs.getString("payload")}).list();
        assertThat(rows).hasSize(4);

        JsonSchemaFactory factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        for (String[] row : rows) {
            Path schemaFile = CONTRACTS.resolve(FOLDER.get(row[0]));
            assertThat(schemaFile).as("schema for " + row[0]).exists();
            JsonSchema schema = factory.getSchema(JSON.readTree(schemaFile.toFile()));
            assertThat(schema.validate(JSON.readTree(row[1]))).as(row[0] + " " + row[1]).isEmpty();
        }
    }

    @Test
    void theSchemasRejectWhatTheyShould() throws Exception {
        JsonSchemaFactory factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        JsonSchema command = factory.getSchema(
                JSON.readTree(CONTRACTS.resolve("commands/loan/ApplyPaymentToLoan.v1.json").toFile()));
        String valid = """
                {"commandId":"%s","sagaId":"%s","paymentId":"%s","loanId":"%s",
                 "amount":{"amount":"1.00","currency":"EUR"},"receivedOn":"2026-03-01"}"""
                .formatted(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID());

        assertThat(command.validate(JSON.readTree(valid))).isEmpty();
        JsonNode numeric = JSON.readTree(valid.replace("\"1.00\"", "1.00"));
        assertThat(command.validate(numeric)).isNotEmpty();
        assertThat(command.validate(JSON.readTree(valid.replace("{\"commandId\"", "{\"extra\":1,\"commandId\"")))).isNotEmpty();

        JsonSchema rejected = factory.getSchema(
                JSON.readTree(CONTRACTS.resolve("replies/loan/PaymentRejectedByLoan.v1.json").toFile()));
        String reply = """
                {"commandId":"%s","sagaId":"%s","paymentId":"%s","loanId":"%s","reason":"%s"}""";
        assertThat(rejected.validate(JSON.readTree(reply.formatted(UUID.randomUUID(), UUID.randomUUID(),
                UUID.randomUUID(), UUID.randomUUID(), "NOT_FOUND")))).isEmpty();
        assertThat(rejected.validate(JSON.readTree(reply.formatted(UUID.randomUUID(), UUID.randomUUID(),
                UUID.randomUUID(), UUID.randomUUID(), "INVALID_AMOUNT")))).isNotEmpty();
    }

    @Test
    void theContractFoldersHoldExactlyTheKnownSchemas() throws Exception {
        assertThat(names("commands/loan")).containsExactly("ApplyPaymentToLoan.v1.json");
        assertThat(names("replies/loan")).containsExactlyInAnyOrder("PaymentAppliedToLoan.v1.json",
                "PaymentRejectedByLoan.v1.json");
        assertThat(names("events/payment")).containsExactlyInAnyOrder("PaymentCompleted.v1.json",
                "PaymentRefunded.v1.json", "RefundIssued.v1.json");
    }

    private static List<String> names(String folder) throws Exception {
        try (Stream<Path> files = Files.list(CONTRACTS.resolve(folder))) {
            return files.map(p -> p.getFileName().toString()).toList();
        }
    }
}
