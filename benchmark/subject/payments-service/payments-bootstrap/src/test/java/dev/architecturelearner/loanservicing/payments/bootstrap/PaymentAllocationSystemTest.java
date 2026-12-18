package dev.architecturelearner.loanservicing.payments.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.bootstrap.LoanServiceApplication;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.common.serialization.StringDeserializer;
import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.MethodOrderer;
import org.junit.jupiter.api.Order;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.TestMethodOrder;
import org.springframework.boot.WebApplicationType;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.http.HttpStatusCode;
import org.springframework.http.MediaType;
import org.springframework.web.client.RestClient;

import java.sql.Connection;
import java.sql.PreparedStatement;
import java.sql.ResultSet;
import java.sql.SQLException;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.concurrent.TimeUnit;
import java.util.function.Predicate;

import static org.assertj.core.api.Assertions.assertThat;
import static org.awaitility.Awaitility.await;

/**
 * P6 end to end: loan-service and payments-service run in one JVM, as two Spring contexts with their own database
 * user, Flyway location and Kafka consumer group, against one Postgres and one Kafka. Everything between them goes
 * through the real outbox, topics, inbox and saga; the relays, the sweeper and the refund worker are fast.
 * <ul>
 *   <li>happy path: the whole payment is applied, the saga completes</li>
 *   <li>overpayment: the excess is refunded, the loan is paid in full</li>
 *   <li>rejection: the whole amount is refunded, with PaymentRefunded</li>
 *   <li>loan-service killed mid-saga: the sweeper resends, and the payment is applied exactly once</li>
 * </ul>
 */
@TestMethodOrder(MethodOrderer.OrderAnnotation.class)
class PaymentAllocationSystemTest {

    private static final String BORROWER = "0190a1b2-0000-7000-8000-000000000001";
    private static final ObjectMapper JSON = new ObjectMapper();

    private static ConfigurableApplicationContext loan;
    private static ConfigurableApplicationContext payments;
    private static RestClient loanApi;
    private static RestClient paymentsApi;

    private static ConfigurableApplicationContext startLoan() {
        return new SpringApplicationBuilder(LoanServiceApplication.class)
                .web(WebApplicationType.SERVLET)
                .run("--server.port=0",
                        "--DATABASE_URL=" + TestInfrastructure.loanDatabaseUrl(),
                        "--KAFKA_BOOTSTRAP_SERVERS=" + TestInfrastructure.kafkaBootstrapServers(),
                        "--spring.flyway.enabled=true",
                        "--spring.flyway.locations=filesystem:" + TestInfrastructure.migrations("loan"),
                        "--loan.outbox.relay.initial-delay=PT0S", "--loan.outbox.relay.interval=PT0.2S",
                        "--loan.outbox.janitor.initial-delay=PT1H");
    }

    private static ConfigurableApplicationContext startPayments() {
        return new SpringApplicationBuilder(PaymentsServiceApplication.class)
                .web(WebApplicationType.SERVLET)
                .properties("spring.config.name=" + PaymentsServiceApplication.CONFIG_NAME)
                .run("--server.port=0",
                        "--payments.outbox.relay.initial-delay=PT0S", "--payments.outbox.relay.interval=PT0.2S",
                        "--payments.saga.sweep-initial-delay=PT1S", "--payments.saga.sweep-interval=PT1S",
                        "--payments.refunds.initial-delay=PT0S", "--payments.refunds.interval=PT0.5S",
                        // Short enough to see resends, long enough that a healthy loan-service answers first.
                        "--payments.saga.timeout=PT4S", "--payments.saga.max-resends=6");
    }

    private static RestClient clientOf(ConfigurableApplicationContext context) {
        return RestClient.builder()
                .baseUrl("http://localhost:" + context.getEnvironment().getProperty("local.server.port"))
                .defaultStatusHandler(HttpStatusCode::isError, (request, response) -> { })
                .build();
    }

    @BeforeAll
    static void startBothServices() {
        loan = startLoan();
        payments = startPayments();
        loanApi = clientOf(loan);
        paymentsApi = clientOf(payments);
    }

    @AfterAll
    static void stopBothServices() {
        if (payments != null) {
            payments.close();
        }
        if (loan != null && loan.isActive()) {
            loan.close();
        }
    }

    // ---- helpers ------------------------------------------------------------------------------------------------

    private static JsonNode body(String json) {
        try {
            return JSON.readTree(json);
        } catch (Exception e) {
            throw new IllegalStateException("Not JSON: " + json, e);
        }
    }

    /** Originates and activates a 1200.00 EUR loan, 6 % over 12 months; returns its id. */
    private static UUID activeLoan() {
        var created = loanApi.post().uri("/v1/loans").contentType(MediaType.APPLICATION_JSON)
                .header("Idempotency-Key", UUID.randomUUID().toString())
                .body("""
                        {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                         "annualRatePercent":6,"termMonths":12,"firstDueDate":"%s"}"""
                        .formatted(BORROWER, LocalDate.now().plusMonths(1)))
                .retrieve().toEntity(String.class);
        assertThat(created.getStatusCode().value()).isEqualTo(201);
        UUID id = UUID.fromString(body(created.getBody()).get("id").asText());
        var activated = loanApi.post().uri("/v1/loans/{id}/activation", id).retrieve().toEntity(String.class);
        assertThat(activated.getStatusCode().value()).isEqualTo(200);
        return id;
    }

    private static JsonNode loanOf(UUID id) {
        return body(loanApi.get().uri("/v1/loans/{id}", id).retrieve().body(String.class));
    }

    private static UUID pay(UUID loanId, String amount) {
        var response = paymentsApi.post().uri("/v1/payments").contentType(MediaType.APPLICATION_JSON)
                .header("Idempotency-Key", UUID.randomUUID().toString())
                .body("""
                        {"loanId":"%s","amount":{"amount":"%s","currency":"EUR"},"receivedOn":"%s"}"""
                        .formatted(loanId, amount, LocalDate.now()))
                .retrieve().toEntity(String.class);
        assertThat(response.getStatusCode().value()).as(response.getBody()).isEqualTo(202);
        assertThat(response.getHeaders().getLocation()).isNotNull();
        return UUID.fromString(body(response.getBody()).get("paymentId").asText());
    }

    private static JsonNode payment(UUID id) {
        return body(paymentsApi.get().uri("/v1/payments/{id}", id).retrieve().body(String.class));
    }

    private static JsonNode awaitStatus(UUID paymentId, String status) {
        await().atMost(60, TimeUnit.SECONDS).pollInterval(Duration.ofMillis(200))
                .untilAsserted(() -> assertThat(payment(paymentId).get("status").asText()).isEqualTo(status));
        return payment(paymentId);
    }

    private static <T> T query(String sql, Object param, java.util.function.Function<ResultSet, T> read) {
        try (Connection connection = TestInfrastructure.ownerConnection();
             PreparedStatement statement = connection.prepareStatement(sql)) {
            statement.setObject(1, param);
            try (ResultSet rs = statement.executeQuery()) {
                rs.next();
                return read.apply(rs);
            }
        } catch (SQLException e) {
            throw new IllegalStateException(e);
        }
    }

    private static long count(String sql, Object param) {
        return query(sql, param, rs -> {
            try {
                return rs.getLong(1);
            } catch (SQLException e) {
                throw new IllegalStateException(e);
            }
        });
    }

    private static String text(String sql, Object param) {
        return query(sql, param, rs -> {
            try {
                return rs.getString(1);
            } catch (SQLException e) {
                throw new IllegalStateException(e);
            }
        });
    }

    /** What {@code payment.events.v1} carries for one payment, by event type. */
    private static Map<String, JsonNode> paymentEvents(UUID paymentId, int expected) {
        Map<String, Object> config = Map.of(
                ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, TestInfrastructure.kafkaBootstrapServers(),
                ConsumerConfig.GROUP_ID_CONFIG, "test-" + UUID.randomUUID(),
                ConsumerConfig.AUTO_OFFSET_RESET_CONFIG, "earliest",
                ConsumerConfig.KEY_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class,
                ConsumerConfig.VALUE_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class);
        Map<String, JsonNode> events = new java.util.LinkedHashMap<>();
        try (KafkaConsumer<String, String> consumer = new KafkaConsumer<>(config)) {
            consumer.subscribe(List.of("payment.events.v1"));
            Instant deadline = Instant.now().plusSeconds(60);
            while (Instant.now().isBefore(deadline) && events.size() < expected) {
                for (ConsumerRecord<String, String> record : consumer.poll(Duration.ofMillis(500))) {
                    JsonNode envelope = body(record.value());
                    if (paymentId.toString().equals(envelope.path("data").path("paymentId").asText())) {
                        events.put(envelope.get("type").asText(), envelope);
                    }
                }
            }
        }
        return events;
    }

    // ---- scenarios ----------------------------------------------------------------------------------------------

    @Test
    @Order(1)
    void aPaymentThatTheLoanTakesInFullCompletes() {
        UUID loanId = activeLoan();

        UUID paymentId = pay(loanId, "100.00");
        JsonNode completed = awaitStatus(paymentId, "COMPLETED");

        assertThat(completed.get("applied").get("amount").asText()).isEqualTo("100.00");
        assertThat(completed.get("refunded").get("amount").asText()).isEqualTo("0.00");
        // 6 % on 1200.00 over 12 months: first interest is 6.00, so 94.00 of the 100.00 repays principal.
        assertThat(loanOf(loanId).get("outstanding").get("amount").asText()).isEqualTo("1106.00");
        assertThat(count("SELECT count(*) FROM payments.refunds WHERE payment_id = ?", paymentId)).isZero();

        Map<String, JsonNode> events = paymentEvents(paymentId, 1);
        assertThat(events).containsOnlyKeys("payment.PaymentCompleted.v1");
        JsonNode envelope = events.get("payment.PaymentCompleted.v1");
        assertThat(envelope.get("source").asText()).isEqualTo("/payments-service");
        assertThat(envelope.get("dataschema").asText()).endsWith("/contracts/events/payment/PaymentCompleted.v1.json");
        assertThat(envelope.get("data").get("applied").get("amount").asText()).isEqualTo("100.00");
    }

    private static UUID paidInFullLoan;

    @Test
    @Order(2)
    void anOverpaymentIsRefundedAndTheLoanIsPaidInFull() {
        UUID loanId = activeLoan();

        UUID paymentId = pay(loanId, "5000.00");
        JsonNode completed = awaitStatus(paymentId, "COMPLETED");

        // The loan took what it was owed (principal plus the first month's interest) and returned the rest.
        assertThat(completed.get("applied").get("amount").asText()).isEqualTo("1239.32");
        assertThat(completed.get("refunded").get("amount").asText()).isEqualTo("3760.68");
        assertThat(loanOf(loanId).get("state").asText()).isEqualTo("PAID_IN_FULL");
        assertThat(loanOf(loanId).get("outstanding").get("amount").asText()).isEqualTo("0.00");
        assertThat(text("SELECT status FROM payments.refunds WHERE payment_id = ?", paymentId)).isEqualTo("ISSUED");
        assertThat(text("SELECT CAST(amount AS text) FROM payments.refunds WHERE payment_id = ?", paymentId))
                .isEqualTo("3760.6800");

        Map<String, JsonNode> events = paymentEvents(paymentId, 2);
        assertThat(events).containsOnlyKeys("payment.RefundIssued.v1", "payment.PaymentCompleted.v1");
        assertThat(events.get("payment.RefundIssued.v1").get("data").get("amount").get("amount").asText())
                .isEqualTo("3760.68");
        paidInFullLoan = loanId;
    }

    @Test
    @Order(3)
    void aPaymentTheLoanRejectsIsRefundedInFull() {
        // The loan of the previous scenario is paid in full: close it, and it takes no more money.
        UUID closed = paidInFullLoan;
        assertThat(loanApi.post().uri("/v1/loans/{id}/closure", closed).retrieve().toEntity(String.class)
                .getStatusCode().value()).isEqualTo(200);
        UUID unknown = UUID.fromString("0190a1b2-0000-7000-8000-0000000000ff");
        UUID draft = UUID.fromString(body(loanApi.post().uri("/v1/loans").contentType(MediaType.APPLICATION_JSON)
                .header("Idempotency-Key", UUID.randomUUID().toString())
                .body("""
                        {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                         "annualRatePercent":6,"termMonths":12,"firstDueDate":"%s"}"""
                        .formatted(BORROWER, LocalDate.now().plusMonths(1)))
                .retrieve().body(String.class)).get("id").asText());

        UUID onClosed = pay(closed, "50.00");
        UUID onUnknown = pay(unknown, "60.00");
        UUID onDraft = pay(draft, "70.00");

        JsonNode closedResult = awaitStatus(onClosed, "REFUNDED");
        JsonNode unknownResult = awaitStatus(onUnknown, "REFUNDED");
        JsonNode draftResult = awaitStatus(onDraft, "REFUNDED");

        assertThat(closedResult.get("reason").asText()).isEqualTo("LOAN_CLOSED");
        assertThat(closedResult.get("refunded").get("amount").asText()).isEqualTo("50.00");
        assertThat(unknownResult.get("reason").asText()).isEqualTo("NOT_FOUND");
        assertThat(draftResult.get("reason").asText()).isEqualTo("LOAN_CLOSED");
        assertThat(text("SELECT status FROM payments.refunds WHERE payment_id = ?", onClosed)).isEqualTo("ISSUED");
        // Nothing was applied: the draft loan is untouched.
        assertThat(loanOf(draft).get("outstanding").get("amount").asText()).isEqualTo("1200.00");

        Map<String, JsonNode> events = paymentEvents(onUnknown, 2);
        assertThat(events).containsOnlyKeys("payment.RefundIssued.v1", "payment.PaymentRefunded.v1");
        assertThat(events.get("payment.PaymentRefunded.v1").get("data").get("reason").asText()).isEqualTo("NOT_FOUND");
    }

    @Test
    @Order(4)
    void killingLoanServiceMidSagaIsRecoveredByAResendAndTheLoanIsChargedOnce() throws Exception {
        UUID loanId = activeLoan();
        loan.close();

        UUID paymentId = pay(loanId, "100.00");
        UUID commandId = UUID.fromString(text("SELECT CAST(command_id AS text) FROM payments.payment_sagas WHERE payment_id = ?",
                paymentId));
        // With nobody to answer, the sweeper resends the same command at least once.
        await().atMost(60, TimeUnit.SECONDS).pollInterval(Duration.ofMillis(300)).untilAsserted(() ->
                assertThat(count("SELECT attempts FROM payments.payment_sagas WHERE payment_id = ?", paymentId))
                        .isGreaterThanOrEqualTo(2));
        assertThat(payment(paymentId).get("status").asText()).isEqualTo("AWAITING_LOAN");
        assertThat(text("SELECT CAST(command_id AS text) FROM payments.payment_sagas WHERE payment_id = ?", paymentId))
                .as("a resend keeps the command id").isEqualTo(commandId.toString());

        loan = startLoan();
        loanApi = clientOf(loan);
        JsonNode completed = awaitStatus(paymentId, "COMPLETED");

        assertThat(completed.get("applied").get("amount").asText()).isEqualTo("100.00");
        // Exactly once: one payment's worth off the balance, and one inbox row for the command however often it was sent.
        assertThat(loanOf(loanId).get("outstanding").get("amount").asText()).isEqualTo("1106.00");
        assertThat(count("SELECT count(*) FROM inbox WHERE message_id = ?", commandId)).isEqualTo(1);
        assertThat(count("SELECT count(*) FROM outbox WHERE aggregate_id = ? AND event_type = 'loan.PaymentApplied.v1'",
                loanId)).isEqualTo(1);
        assertThat(count("SELECT count(*) FROM outbox WHERE aggregate_id = ? AND event_type = 'loan.PaymentAppliedToLoan.v1'",
                loanId)).isEqualTo(1);
        assertThat(paymentEvents(paymentId, 1)).containsOnlyKeys("payment.PaymentCompleted.v1");
    }
}
