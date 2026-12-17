package dev.architecturelearner.loanservicing.payments.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.test.annotation.DirtiesContext;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;

import javax.sql.DataSource;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Duration;
import java.time.Instant;
import java.util.List;
import java.util.UUID;
import java.util.function.BooleanSupplier;
import java.util.function.Predicate;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * Payments on a real broker (ADR-0024): the saga's command and events leave through the outbox relay, the loan's
 * replies and events arrive through the listeners, with an inbox, retries and a dead-letter topic. The loan's side is
 * played by the test. The context is closed afterwards so its consumers do not steal later tests' messages.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        PaymentsServiceApplication.CONFIG_NAME, "payments.messaging.enabled=true",
        "payments.sagas.scheduling.enabled=true", "payments.sagas.refund-interval=PT0.2S",
        "payments.outbox.relay.interval=PT0.1S", "payments.messaging.retry.initial-interval=PT0.05S",
        "payments.messaging.retry.max-interval=PT0.2S"})
class PaymentsKafkaTest {

    private static final Path SCHEMAS = Path.of(System.getProperty("basedir", "."))
            .resolve("../../contracts/events").toAbsolutePath().normalize();
    private static final Duration WAIT = Duration.ofSeconds(60);

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KafkaSupport::bootstrapServers);
    }

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;
    @Autowired DataSource dataSource;

    private ResponseEntity<String> post(String loanId, String amount) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", UUID.randomUUID().toString());
        String body = "{\"loanId\":\"" + loanId + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}";
        return rest.postForEntity("/v1/payments", new HttpEntity<>(body, headers), String.class);
    }

    private JsonNode accept(String loanId, String amount) throws Exception {
        return mapper.readTree(post(loanId, amount).getBody());
    }

    private JsonNode status(String paymentId) throws Exception {
        return mapper.readTree(rest.getForObject("/v1/payments/" + paymentId, String.class));
    }

    private void awaitStatus(String paymentId, String expected) throws Exception {
        await(() -> {
            try {
                return expected.equals(status(paymentId).get("status").asText());
            } catch (Exception e) {
                return false;
            }
        });
        assertThat(status(paymentId).get("status").asText()).isEqualTo(expected);
    }

    private static void await(BooleanSupplier condition) throws InterruptedException {
        long deadline = System.nanoTime() + WAIT.toNanos();
        while (!condition.getAsBoolean() && System.nanoTime() < deadline) {
            Thread.sleep(100);
        }
    }

    private static boolean about(ConsumerRecord<String, String> record, String type, String paymentId) {
        try {
            JsonNode envelope = KafkaSupport.envelope(record);
            return envelope.get("type").asText().equals(type)
                    && envelope.get("data").path("paymentId").asText().equals(paymentId);
        } catch (RuntimeException e) {
            return false;
        }
    }

    private JsonNode eventOf(String topic, String type, String paymentId) {
        Predicate<List<ConsumerRecord<String, String>>> found = records -> records.stream()
                .anyMatch(r -> about(r, type, paymentId));
        return KafkaSupport.consume(topic, found, WAIT).stream().filter(r -> about(r, type, paymentId)).findFirst()
                .map(KafkaSupport::envelope).orElseThrow(() -> new AssertionError("no " + type + " for " + paymentId));
    }

    private void assertValid(JsonNode envelope) throws Exception {
        String type = envelope.get("type").asText();
        String directory = type.substring(0, type.indexOf('.'));
        String file = type.substring(type.indexOf('.') + 1) + ".json";
        var schema = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012)
                .getSchema(Files.readString(SCHEMAS.resolve(directory).resolve(file)));
        assertThat(schema.validate(envelope.get("data"))).as(envelope.toString()).isEmpty();
    }

    private static String envelope(UUID id, String type, String loanId, String data) {
        return "{\"id\":\"" + id + "\",\"type\":\"" + type + "\",\"source\":\"/loan-service\",\"subject\":\"" + loanId
                + "\",\"time\":\"" + Instant.now() + "\",\"data\":" + data + "}";
    }

    private static String ids(JsonNode command) {
        return "\"sagaId\":\"" + command.get("data").get("sagaId").asText() + "\",\"commandId\":\""
                + command.get("data").get("commandId").asText() + "\",\"paymentId\":\""
                + command.get("data").get("paymentId").asText() + "\",\"loanId\":\""
                + command.get("data").get("loanId").asText() + "\"";
    }

    private static String applied(JsonNode command, String applied, String excess) {
        return "{" + ids(command) + ",\"applied\":{\"amount\":\"" + applied + "\",\"currency\":\"EUR\"},"
                + "\"excess\":{\"amount\":\"" + excess + "\",\"currency\":\"EUR\"}}";
    }

    private JsonNode commandFor(String paymentId) {
        return eventOf("loan.commands.v1", "payments.ApplyPaymentToLoan.v1", paymentId);
    }

    // ---- outgoing ----

    @Test
    void theSagaCommandReachesTheLoanCommandsTopicKeyedByTheLoan() throws Exception {
        String loan = UUID.randomUUID().toString();
        String paymentId = accept(loan, "250.00").get("id").asText();

        JsonNode command = commandFor(paymentId);

        assertValid(command);
        assertThat(command.get("source").asText()).isEqualTo("/payments-service");
        assertThat(command.get("subject").asText()).isEqualTo(loan);
        assertThat(command.get("data").get("amount").get("amount").asText()).isEqualTo("250.00");
        assertThat(command.get("data").get("loanId").asText()).isEqualTo(loan);
        var records = KafkaSupport.consume("loan.commands.v1",
                found -> found.stream().anyMatch(r -> about(r, "payments.ApplyPaymentToLoan.v1", paymentId)), WAIT);
        assertThat(records).filteredOn(r -> about(r, "payments.ApplyPaymentToLoan.v1", paymentId))
                .allSatisfy(r -> assertThat(r.key()).isEqualTo(loan));
    }

    // ---- the three paths, with the loan played by the test ----

    @Test
    void aReplyAppliedInFullCompletesThePaymentAndPublishesPaymentCompleted() throws Exception {
        String loan = UUID.randomUUID().toString();
        String paymentId = accept(loan, "100.00").get("id").asText();
        JsonNode command = commandFor(paymentId);

        KafkaSupport.send("loan.replies.v1", loan, envelope(UUID.randomUUID(), "loan.PaymentAppliedToLoan.v1", loan,
                applied(command, "100.00", "0.00")));

        awaitStatus(paymentId, "COMPLETED");
        JsonNode completed = eventOf("payment.events.v1", "payments.PaymentCompleted.v1", paymentId);
        assertValid(completed);
        assertThat(completed.get("data").get("applied").get("amount").asText()).isEqualTo("100.00");
        assertThat(completed.get("data").get("refunded").get("amount").asText()).isEqualTo("0.00");
    }

    @Test
    void anOverpaymentIsRefundedAndCompletes() throws Exception {
        String loan = UUID.randomUUID().toString();
        String paymentId = accept(loan, "100.00").get("id").asText();
        JsonNode command = commandFor(paymentId);

        KafkaSupport.send("loan.replies.v1", loan, envelope(UUID.randomUUID(), "loan.PaymentAppliedToLoan.v1", loan,
                applied(command, "80.00", "20.00")));

        awaitStatus(paymentId, "COMPLETED");
        JsonNode requested = eventOf("payment.events.v1", "payments.RefundRequested.v1", paymentId);
        assertValid(requested);
        assertThat(requested.get("data").get("amount").get("amount").asText()).isEqualTo("20.00");
        assertThat(requested.get("data").get("reason").asText()).isEqualTo("EXCESS");
        JsonNode completed = eventOf("payment.events.v1", "payments.PaymentCompleted.v1", paymentId);
        assertValid(completed);
        assertThat(completed.get("data").get("refunded").get("amount").asText()).isEqualTo("20.00");
    }

    @Test
    void aRejectionIsCompensatedAndPublishesPaymentRefunded() throws Exception {
        String loan = UUID.randomUUID().toString();
        String paymentId = accept(loan, "100.00").get("id").asText();
        JsonNode command = commandFor(paymentId);

        KafkaSupport.send("loan.replies.v1", loan, envelope(UUID.randomUUID(), "loan.PaymentRejectedByLoan.v1", loan,
                "{" + ids(command) + ",\"reason\":\"LOAN_CLOSED\"}"));

        awaitStatus(paymentId, "REFUNDED");
        JsonNode refunded = eventOf("payment.events.v1", "payments.PaymentRefunded.v1", paymentId);
        assertValid(refunded);
        assertThat(refunded.get("data").get("reason").asText()).isEqualTo("LOAN_CLOSED");
        assertThat(refunded.get("data").get("amount").get("amount").asText()).isEqualTo("100.00");
    }

    // ---- inbox, DLT, loan_view ----

    @Test
    void aReplyDeliveredTwiceHasOneEffect() throws Exception {
        String loan = UUID.randomUUID().toString();
        String paymentId = accept(loan, "100.00").get("id").asText();
        JsonNode command = commandFor(paymentId);
        UUID envelopeId = UUID.randomUUID();
        String reply = envelope(envelopeId, "loan.PaymentAppliedToLoan.v1", loan, applied(command, "100.00", "0.00"));

        KafkaSupport.send("loan.replies.v1", loan, reply);
        KafkaSupport.send("loan.replies.v1", loan, reply);
        // same key, same partition: once the marker has been handled, both copies have been too
        String markerPayment = accept(loan, "5.00").get("id").asText();
        KafkaSupport.send("loan.replies.v1", loan, envelope(UUID.randomUUID(), "loan.PaymentAppliedToLoan.v1", loan,
                applied(commandFor(markerPayment), "5.00", "0.00")));
        awaitStatus(markerPayment, "COMPLETED");

        awaitStatus(paymentId, "COMPLETED");
        TestDb db = new TestDb(dataSource);
        assertThat(db.count("SELECT count(*) FROM inbox WHERE message_id = ?", envelopeId)).isEqualTo(1);
        assertThat(db.count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentCompleted.v1' "
                + "AND payload->>'paymentId' = ?", paymentId)).isEqualTo(1);
    }

    @Test
    void aMessageThatCannotBeParsedGoesToTheDeadLetterTopic() {
        String poison = "{\"this\":\"is not a reply\"}";
        KafkaSupport.send("loan.replies.v1", "poison-" + UUID.randomUUID(), poison);

        var dead = KafkaSupport.consume("loan.replies.v1.dlt",
                records -> records.stream().anyMatch(r -> r.value().equals(poison)), WAIT);

        assertThat(dead).anyMatch(r -> r.value().equals(poison));
    }

    @Test
    void loanEventsFillTheLoanViewCache() throws Exception {
        String loan = UUID.randomUUID().toString();
        KafkaSupport.send("loan.events.v1", loan, envelope(UUID.randomUUID(), "loan.LoanOriginated.v1", loan,
                "{\"loanId\":\"" + loan + "\",\"principal\":{\"amount\":\"1000.00\",\"currency\":\"EUR\"}}"));
        KafkaSupport.send("loan.events.v1", loan, envelope(UUID.randomUUID(), "loan.LoanActivated.v1", loan,
                "{\"loanId\":\"" + loan + "\",\"on\":\"2030-01-10\"}"));

        TestDb db = new TestDb(dataSource);
        await(() -> db.count("SELECT count(*) FROM loan_view WHERE loan_id = ?::uuid AND state = 'ACTIVE'", loan) == 1);

        assertThat(db.text("SELECT currency || '/' || state FROM loan_view WHERE loan_id = ?::uuid", loan))
                .isEqualTo("EUR/ACTIVE");
    }
}
