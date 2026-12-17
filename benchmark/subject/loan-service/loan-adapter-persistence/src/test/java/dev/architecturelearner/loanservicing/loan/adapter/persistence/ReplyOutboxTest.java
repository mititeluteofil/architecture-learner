package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.nio.file.Path;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** ADR-0024: replies go through the outbox to {@code loan.replies.v1}, and their data matches the reply schemas. */
class ReplyOutboxTest {

    private static final Path SCHEMAS = Path.of("../../contracts/replies/loan");
    private static final ObjectMapper JSON = new ObjectMapper();

    private final PostgresFixture db = new PostgresFixture();

    @BeforeEach
    void clean() {
        db.clean();
    }

    private static String applied(UUID loan) {
        return """
                {"commandId":"%s","sagaId":"%s","paymentId":"%s","loanId":"%s",
                 "applied":{"amount":"100.00","currency":"EUR"},"excess":{"amount":"0.00","currency":"EUR"}}"""
                .formatted(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(), loan);
    }

    private static String rejected(UUID loan) {
        return """
                {"commandId":"%s","sagaId":"%s","paymentId":"%s","loanId":"%s","reason":"LOAN_CLOSED"}"""
                .formatted(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(), loan);
    }

    @Test
    void aReplyIsOutboxedForTheRepliesTopicAndAnEventForTheEventsTopic() {
        UUID loan = UUID.randomUUID();

        db.inTx(() -> db.outboxWriter.appendReply(loan, "loan.PaymentAppliedToLoan.v1", applied(loan)));

        var rows = db.inTx(() -> db.outbox.lockBatch(10));
        assertThat(rows).singleElement().satisfies(row -> {
            assertThat(row.topic()).isEqualTo("loan.replies.v1");
            assertThat(row.eventType()).isEqualTo("loan.PaymentAppliedToLoan.v1");
            assertThat(row.aggregateId()).isEqualTo(loan);
        });
    }

    @Test
    void theReplyDataValidatesAgainstItsSchema() throws Exception {
        UUID loan = UUID.randomUUID();
        var factory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);

        for (String[] reply : new String[][]{
                {"PaymentAppliedToLoan.v1.json", applied(loan)},
                {"PaymentRejectedByLoan.v1.json", rejected(loan)}}) {
            var schema = factory.getSchema(JSON.readTree(SCHEMAS.resolve(reply[0]).toFile()));
            assertThat(schema.validate(JSON.readTree(reply[1]))).as(reply[0]).isEmpty();
        }
        var rejection = factory.getSchema(JSON.readTree(SCHEMAS.resolve("PaymentRejectedByLoan.v1.json").toFile()));
        assertThat(rejection.validate(JSON.readTree(rejected(loan).replace("LOAN_CLOSED", "SOMETHING_ELSE"))))
                .isNotEmpty();
    }

    @Test
    void aReplyNeedsATransaction() {
        UUID loan = UUID.randomUUID();

        assertThatThrownBy(() -> db.outboxWriter.appendReply(loan, "loan.PaymentAppliedToLoan.v1", applied(loan)))
                .isInstanceOf(IllegalStateException.class);
    }
}
