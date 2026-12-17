package dev.architecturelearner.loanservicing.payments;

import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.core.ParameterizedTypeReference;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** The service over HTTP and a real Postgres, with the loan-service side played by calling the reply use case. */
@PaymentsSpringBootTest
class PaymentsServiceEndToEndTest {

    private static final ParameterizedTypeReference<Map<String, Object>> JSON = new ParameterizedTypeReference<>() {};
    private static final Currency EUR = Currency.getInstance("EUR");

    @Autowired
    TestRestTemplate http;
    @Autowired
    HandleLoanReply replies;
    @Autowired
    IssueRefunds refundWorker;
    @Autowired
    SweepSagas sweeper;
    @Autowired
    JdbcClient jdbc;

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private ResponseEntity<Map<String, Object>> post(String key, String amount) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", key);
        Map<String, Object> body = Map.of("loanId", loanFor(key),
            "amount", Map.of("amount", amount, "currency", "EUR"), "receivedOn", "2030-01-15");
        return http.exchange("/v1/payments", HttpMethod.POST, new HttpEntity<>(body, headers), JSON);
    }

    /** The same key always means the same loan, so a replay is a replay. */
    private static String loanFor(String key) {
        return UUID.nameUUIDFromBytes(key.getBytes(java.nio.charset.StandardCharsets.UTF_8)).toString();
    }

    private Map<String, Object> get(Object id) {
        return http.exchange("/v1/payments/" + id, HttpMethod.GET, null, JSON).getBody();
    }

    private UUID sagaOf(Object paymentId) {
        return jdbc.sql("SELECT id FROM payment_sagas WHERE payment_id = :p").param("p", UUID.fromString(paymentId.toString()))
            .query(UUID.class).single();
    }

    private UUID commandOf(UUID saga) {
        return jdbc.sql("SELECT command_id FROM payment_sagas WHERE id = :s").param("s", saga).query(UUID.class).single();
    }

    @Test
    void receivingAPaymentStoresItAndQueuesTheCommandInTheOutbox() {
        var response = post("e2e-receive", "150.00");

        assertThat(response.getStatusCode().value()).isEqualTo(202);
        Object id = response.getBody().get("id");
        assertThat(response.getHeaders().getLocation()).hasToString("/v1/payments/" + id);
        assertThat(response.getBody()).containsEntry("status", "AWAITING_LOAN");
        UUID saga = sagaOf(id);
        UUID command = commandOf(saga);
        var outbox = jdbc.sql("SELECT topic, message_key, event_type, payload->>'id' AS envelope_id FROM outbox "
                + "WHERE payload->'data'->>'sagaId' = :saga")
            .param("saga", saga.toString()).query((rs, n) -> List.of(rs.getString("topic"), rs.getString("message_key"),
                rs.getString("event_type"), rs.getString("envelope_id"))).list();
        assertThat(outbox).singleElement().isEqualTo(List.of("loan.commands.v1",
            response.getBody().get("loanId").toString(), "payment.ApplyPaymentToLoan.v1", command.toString()));
    }

    @Test
    void replayingAKeyReturnsTheSamePaymentAndAnotherBodyIsRefused() {
        var first = post("e2e-replay", "10.00");
        var second = post("e2e-replay", "10.00");

        assertThat(second.getStatusCode().value()).isEqualTo(202);
        assertThat(second.getBody().get("id")).isEqualTo(first.getBody().get("id"));
        assertThat(jdbc.sql("SELECT count(*) FROM payments WHERE idempotency_key = 'e2e-replay'")
            .query(Long.class).single()).isEqualTo(1);

        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", "e2e-replay");
        var other = http.exchange("/v1/payments", HttpMethod.POST, new HttpEntity<>(Map.of(
            "loanId", loanFor("e2e-replay"), "amount", Map.of("amount", "99.00", "currency", "EUR"),
            "receivedOn", "2030-01-15"), headers), JSON);
        assertThat(other.getStatusCode().value()).isEqualTo(422);
        assertThat(other.getBody()).containsEntry("code", "idempotency-conflict");
    }

    @Test
    void anOverpaymentIsRefundedAndCompletesAndTheEventsAreInTheOutbox() {
        Object id = post("e2e-over", "150.00").getBody().get("id");
        UUID saga = sagaOf(id);

        replies.handle(new HandleLoanReply.Applied(new SagaId(saga), new CommandId(commandOf(saga)), eur("100"),
            eur("50")));
        assertThat(get(id)).containsEntry("status", "REFUND_PENDING");

        assertThat(refundWorker.issuePending()).isGreaterThanOrEqualTo(1);

        Map<String, Object> done = get(id);
        assertThat(done).containsEntry("status", "COMPLETED");
        assertThat(done.get("refunds")).asList().singleElement().satisfies(refund -> {
            Map<?, ?> map = (Map<?, ?>) refund;
            assertThat(map.get("cause")).isEqualTo("EXCESS");
            assertThat(map.get("status")).isEqualTo("ISSUED");
        });
        var events = jdbc.sql("SELECT event_type FROM outbox WHERE topic = 'payment.events.v1' "
                + "AND payload->'data'->>'paymentId' = :p ORDER BY occurred_at")
            .param("p", id.toString()).query(String.class).list();
        assertThat(events).containsExactly("payment.RefundIssued.v1", "payment.PaymentCompleted.v1");
    }

    @Test
    void aRejectionRefundsTheWholePayment() {
        Object id = post("e2e-reject", "40.00").getBody().get("id");
        UUID saga = sagaOf(id);

        replies.handle(new HandleLoanReply.Rejected(new SagaId(saga), new CommandId(commandOf(saga)),
            RejectionReason.NOT_FOUND));
        refundWorker.issuePending();

        Map<String, Object> done = get(id);
        assertThat(done).containsEntry("status", "REFUNDED").containsEntry("rejectionReason", "NOT_FOUND");
    }

    @Test
    void theSweeperLeavesFreshSagasAlone() {
        post("e2e-sweep", "5.00");

        assertThat(sweeper.sweep()).isZero();
    }

    @Test
    void anUnknownPaymentIs404() {
        var response = http.exchange("/v1/payments/" + UUID.randomUUID(), HttpMethod.GET, null, JSON);

        assertThat(response.getStatusCode().value()).isEqualTo(404);
        assertThat(response.getBody()).containsEntry("code", "payment-not-found");
    }

    @Test
    void theTablesLiveInThePaymentsSchemaOnly() {
        assertThat(jdbc.sql("SELECT current_schema()").query(String.class).single()).isEqualTo("payments");
        assertThat(jdbc.sql("""
                SELECT table_name FROM information_schema.tables
                 WHERE table_schema = 'payments' AND table_name IN
                       ('payments', 'payment_sagas', 'refunds', 'outbox', 'inbox', 'loan_view')
                """).query(String.class).list()).hasSize(6);
        assertThat(jdbc.sql("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'")
            .query(Long.class).single()).isZero();
    }
}
