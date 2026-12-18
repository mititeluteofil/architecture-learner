package dev.architecturelearner.loanservicing.loan.bootstrap;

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
import java.math.BigDecimal;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Duration;
import java.time.LocalDate;
import java.util.List;
import java.util.UUID;
import java.util.function.Predicate;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * The loan command listener on a real broker (ADR-0024): reply per command, one effect per {@code commandId}
 * (even when a resend arrives under a new envelope id), rejections that are still answered, and poison messages
 * on the dead-letter topic. The context is closed afterwards so its consumer does not steal later tests' commands.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "loan.messaging.enabled=true", "loan.outbox.relay.interval=PT0.1S",
        "loan.messaging.retry.initial-interval=PT0.05S", "loan.messaging.retry.max-interval=PT0.2S"})
class LoanCommandsListenerKafkaTest {

    private static final String COMMANDS = "loan.commands.v1";
    private static final String REPLIES = "loan.replies.v1";
    private static final Path SCHEMAS = Path.of(System.getProperty("basedir", "."))
            .resolve("../../contracts/events/loan").toAbsolutePath().normalize();
    private static final Duration WAIT = Duration.ofSeconds(60);

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KafkaSupport::bootstrapServers);
    }

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;
    @Autowired DataSource dataSource;

    private ResponseEntity<String> post(String path, String body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", UUID.randomUUID().toString());
        return rest.postForEntity(path, new HttpEntity<>(body, headers), String.class);
    }

    private String loan(boolean activate) throws Exception {
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        ResponseEntity<String> created = post("/v1/loans", originate);
        if (activate) {
            rest.postForEntity(created.getHeaders().getLocation().toString() + "/activation", null, String.class);
        }
        return mapper.readTree(created.getBody()).get("id").asText();
    }

    private static String send(String loanId, UUID commandId, String amount, String currency) {
        String message = CommandMessages.applyPayment(UUID.randomUUID(), commandId, UUID.randomUUID(),
                UUID.randomUUID(), loanId, amount, currency);
        KafkaSupport.send(COMMANDS, loanId, message);
        return message;
    }

    private List<JsonNode> repliesTo(UUID commandId, int expected) {
        Predicate<List<ConsumerRecord<String, String>>> enough = records -> records.stream()
                .filter(r -> isReplyTo(r, commandId)).count() >= expected;
        return KafkaSupport.consume(REPLIES, enough, WAIT).stream().filter(r -> isReplyTo(r, commandId))
                .map(KafkaSupport::envelope).toList();
    }

    private static boolean isReplyTo(ConsumerRecord<String, String> record, UUID commandId) {
        return KafkaSupport.envelope(record).get("data").get("commandId").asText().equals(commandId.toString());
    }

    private void assertValid(JsonNode reply) throws Exception {
        String file = reply.get("type").asText().replaceFirst("^loan\\.", "") + ".json";
        var schema = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012)
                .getSchema(Files.readString(SCHEMAS.resolve(file)));
        assertThat(schema.validate(reply.get("data"))).as(reply.toString()).isEmpty();
    }

    private long inboxRows(UUID commandId) {
        return new TestDb(dataSource).count("SELECT count(*) FROM inbox WHERE message_id = ?", commandId);
    }

    private BigDecimal outstanding(String loanId) throws Exception {
        return new BigDecimal(mapper.readTree(rest.getForObject("/v1/loans/" + loanId, String.class))
                .get("outstanding").get("amount").asText());
    }

    @Test
    void aCommandIsAppliedAndAnsweredOnTheRepliesTopic() throws Exception {
        String loanId = loan(true);
        UUID commandId = UUID.randomUUID();
        send(loanId, commandId, "400.00", "EUR");

        JsonNode reply = repliesTo(commandId, 1).get(0);
        assertThat(reply.get("type").asText()).isEqualTo("loan.PaymentAppliedToLoan.v1");
        assertThat(reply.get("subject").asText()).isEqualTo(loanId);
        assertThat(reply.get("data").get("applied").get("amount").asText()).isEqualTo("400.00");
        assertThat(reply.get("data").get("excess").get("amount").asText()).isEqualTo("0.00");
        assertThat(reply.get("data").get("loanId").asText()).isEqualTo(loanId);
        assertValid(reply);
        assertThat(inboxRows(commandId)).isEqualTo(1);
        assertThat(outstanding(loanId)).isEqualByComparingTo("616.70");
    }

    @Test
    void anOverpaymentRepliesWithTheExcess() throws Exception {
        String loanId = loan(true);
        UUID commandId = UUID.randomUUID();
        send(loanId, commandId, "5000.00", "EUR");

        JsonNode reply = repliesTo(commandId, 1).get(0);
        assertThat(reply.get("type").asText()).isEqualTo("loan.PaymentAppliedToLoan.v1");
        assertThat(reply.get("data").get("excess").get("amount").asText()).isNotEqualTo("0.00");
        assertValid(reply);
    }

    @Test
    void aResendUnderANewEnvelopeIdIsAppliedOnceAndAnsweredOnce() throws Exception {
        String loanId = loan(true);
        UUID commandId = UUID.randomUUID();
        UUID sagaId = UUID.randomUUID();
        UUID paymentId = UUID.randomUUID();
        for (int i = 0; i < 3; i++) {
            KafkaSupport.send(COMMANDS, loanId, CommandMessages.applyPayment(UUID.randomUUID(), commandId, sagaId,
                    paymentId, loanId, "100.00", "EUR"));
        }
        // Same key, same partition: once the marker is answered, the three copies have all been handled.
        UUID marker = UUID.randomUUID();
        send(loanId, marker, "1.00", "EUR");
        repliesTo(marker, 1);

        assertThat(repliesTo(commandId, 1)).hasSize(1);
        assertThat(inboxRows(commandId)).isEqualTo(1);
        // 101.00 in total: 100.00 once and the marker's 1.00 (a second 100.00 would leave less outstanding).
        assertThat(outstanding(loanId)).isGreaterThan(new BigDecimal("700.00"));
        assertThat(new BigDecimal("1000.00").subtract(outstanding(loanId))).isLessThan(new BigDecimal("101.00"));
    }

    @Test
    void aRefusedPaymentIsStillAnsweredWithARejection() throws Exception {
        String draft = loan(false);
        UUID closed = UUID.randomUUID();
        send(draft, closed, "100.00", "EUR");
        JsonNode closedReply = repliesTo(closed, 1).get(0);
        assertThat(closedReply.get("type").asText()).isEqualTo("loan.PaymentRejectedByLoan.v1");
        assertThat(closedReply.get("data").get("reason").asText()).isEqualTo("LOAN_CLOSED");
        assertValid(closedReply);
        // The refusal did not roll the inbox row back: the reply and its row commit together.
        assertThat(inboxRows(closed)).isEqualTo(1);

        UUID missing = UUID.randomUUID();
        send("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b", missing, "100.00", "EUR");
        assertThat(repliesTo(missing, 1).get(0).get("data").get("reason").asText()).isEqualTo("NOT_FOUND");

        UUID usd = UUID.randomUUID();
        send(loan(true), usd, "100.00", "USD");
        JsonNode mismatch = repliesTo(usd, 1).get(0);
        assertThat(mismatch.get("data").get("reason").asText()).isEqualTo("CURRENCY_MISMATCH");
        assertValid(mismatch);
    }

    @Test
    void aMessageThatCannotBeParsedGoesStraightToTheDeadLetterTopic() {
        String poison = "{\"this\":\"is not a command\"}";
        KafkaSupport.send(COMMANDS, "poison-" + UUID.randomUUID(), poison);

        List<ConsumerRecord<String, String>> dead = KafkaSupport.consume(COMMANDS + ".dlt",
                records -> records.stream().anyMatch(r -> r.value().equals(poison)), WAIT);

        assertThat(dead).anyMatch(r -> r.value().equals(poison));
    }

    @Test
    void aCommandWithAnUnreadableAmountIsDeadLettered() {
        String loanId = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
        String bad = CommandMessages.applyPayment(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(),
                UUID.randomUUID(), loanId, "ten", "EUR");
        KafkaSupport.send(COMMANDS, loanId, bad);

        List<ConsumerRecord<String, String>> dead = KafkaSupport.consume(COMMANDS + ".dlt",
                records -> records.stream().anyMatch(r -> r.value().equals(bad)), WAIT);

        assertThat(dead).anyMatch(r -> r.value().equals(bad));
    }
}
