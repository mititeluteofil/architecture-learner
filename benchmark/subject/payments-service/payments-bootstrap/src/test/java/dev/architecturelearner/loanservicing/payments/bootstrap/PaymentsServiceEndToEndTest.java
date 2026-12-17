package dev.architecturelearner.loanservicing.payments.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.ProcessRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import javax.sql.DataSource;
import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** HTTP in, saga and outbox in the real database; the loan's replies are fed in by hand. */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT,
        properties = PaymentsServiceApplication.CONFIG_NAME)
class PaymentsServiceEndToEndTest {

    private static final String LOAN = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;
    @Autowired DataSource dataSource;
    @Autowired HandleLoanReply loanReplies;
    @Autowired ProcessRefunds processRefunds;
    @Autowired SweepSagas sweepSagas;

    private TestDb db() {
        return new TestDb(dataSource);
    }

    private ResponseEntity<String> post(String key, String body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (key != null) {
            headers.set("Idempotency-Key", key);
        }
        return rest.postForEntity("/v1/payments", new HttpEntity<>(body, headers), String.class);
    }

    private static String body(String loan, String amount) {
        return "{\"loanId\":\"" + loan + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}";
    }

    private JsonNode json(ResponseEntity<String> response) throws Exception {
        return mapper.readTree(response.getBody());
    }

    private JsonNode payment(String id) throws Exception {
        return json(rest.getForEntity("/v1/payments/" + id, String.class));
    }

    /** Accepts a payment on a fresh loan; returns its id. */
    private String accept(String amount) throws Exception {
        ResponseEntity<String> accepted = post(UUID.randomUUID().toString(), body(UUID.randomUUID().toString(), amount));
        assertThat(accepted.getStatusCode()).isEqualTo(HttpStatus.ACCEPTED);
        return json(accepted).get("id").asText();
    }

    private UUID sagaOf(String paymentId) {
        return db().uuid("SELECT id FROM payment_sagas WHERE payment_id = ?::uuid", paymentId);
    }

    private HandleLoanReply.Applied applied(String paymentId, String applied, String excess) {
        UUID saga = sagaOf(paymentId);
        return new HandleLoanReply.Applied(UUID.randomUUID(), saga,
                PaymentAllocationSaga.commandId(new SagaId(saga), Step.APPLY_TO_LOAN),
                new Money(new BigDecimal(applied), Currency.getInstance("EUR")),
                new Money(new BigDecimal(excess), Currency.getInstance("EUR")));
    }

    @Test
    void aPaymentIsAcceptedStoredAndTheCommandIsInTheOutbox() throws Exception {
        String loan = UUID.randomUUID().toString();
        ResponseEntity<String> accepted = post("accept-" + UUID.randomUUID(), body(loan, "400.00"));

        assertThat(accepted.getStatusCode()).isEqualTo(HttpStatus.ACCEPTED);
        String id = json(accepted).get("id").asText();
        assertThat(accepted.getHeaders().getLocation().toString()).isEqualTo("/v1/payments/" + id);
        assertThat(json(accepted).get("status").asText()).isEqualTo("AWAITING_LOAN");

        JsonNode read = payment(id);
        assertThat(read.get("status").asText()).isEqualTo("AWAITING_LOAN");
        assertThat(read.get("loanId").asText()).isEqualTo(loan);
        assertThat(read.get("amount").get("amount").asText()).isEqualTo("400.00");
        assertThat(db().count("SELECT count(*) FROM payment_sagas WHERE payment_id = ?::uuid AND state = 'AWAITING_LOAN' "
                + "AND step = 'APPLY_TO_LOAN' AND attempts = 0 AND deadline IS NOT NULL AND version = 1", id))
                .isEqualTo(1);
        UUID saga = sagaOf(id);
        assertThat(db().text("SELECT payload->>'commandId' FROM outbox WHERE aggregate_id = ?::uuid "
                + "AND event_type = 'payments.ApplyPaymentToLoan.v1'", loan))
                .isEqualTo(PaymentAllocationSaga.commandId(new SagaId(saga), Step.APPLY_TO_LOAN).toString());
    }

    @Test
    void aReplayedPostIsOnePayment() throws Exception {
        String key = "replay-" + UUID.randomUUID();
        String loan = UUID.randomUUID().toString();

        ResponseEntity<String> first = post(key, body(loan, "10.00"));
        ResponseEntity<String> second = post(key, body(loan, "10.00"));

        assertThat(second.getStatusCode()).isEqualTo(HttpStatus.ACCEPTED);
        assertThat(json(second).get("id").asText()).isEqualTo(json(first).get("id").asText());
        assertThat(db().count("SELECT count(*) FROM payments WHERE loan_id = ?::uuid", loan)).isEqualTo(1);
        assertThat(post(key, body(loan, "11.00")).getStatusCode()).isEqualTo(HttpStatus.UNPROCESSABLE_ENTITY);
    }

    @Test
    void aPaymentAppliedInFullCompletes() throws Exception {
        String id = accept("100.00");

        loanReplies.handle(applied(id, "100.00", "0.00"));

        JsonNode read = payment(id);
        assertThat(read.get("status").asText()).isEqualTo("COMPLETED");
        assertThat(read.get("applied").get("amount").asText()).isEqualTo("100.00");
        assertThat(db().count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentCompleted.v1' "
                + "AND payload->>'paymentId' = ?", id)).isEqualTo(1);
    }

    @Test
    void anOverpaymentIsRefundedByTheRefundWorkerThenCompletes() throws Exception {
        String id = accept("100.00");

        loanReplies.handle(applied(id, "80.00", "20.00"));
        assertThat(payment(id).get("status").asText()).isEqualTo("REFUND_PENDING");
        assertThat(db().count("SELECT count(*) FROM outbox WHERE event_type = 'payments.RefundRequested.v1' "
                + "AND payload->>'paymentId' = ?", id)).isEqualTo(1);
        processRefunds.process();

        JsonNode read = payment(id);
        assertThat(read.get("status").asText()).isEqualTo("COMPLETED");
        assertThat(read.get("refunded").get("amount").asText()).isEqualTo("20.00");
        assertThat(db().count("SELECT count(*) FROM refunds WHERE payment_id = ?::uuid AND status = 'SUCCEEDED'", id))
                .isEqualTo(1);
    }

    @Test
    void aRejectionIsCompensatedWithAFullRefund() throws Exception {
        String id = accept("100.00");
        UUID saga = sagaOf(id);

        loanReplies.handle(new HandleLoanReply.Rejected(UUID.randomUUID(), saga,
                PaymentAllocationSaga.commandId(new SagaId(saga), Step.APPLY_TO_LOAN), RejectionReason.LOAN_CLOSED));
        processRefunds.process();

        JsonNode read = payment(id);
        assertThat(read.get("status").asText()).isEqualTo("REFUNDED");
        assertThat(read.get("rejectionReason").asText()).isEqualTo("LOAN_CLOSED");
        assertThat(read.get("refunded").get("amount").asText()).isEqualTo("100.00");
        assertThat(db().count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentRefunded.v1' "
                + "AND payload->>'paymentId' = ?", id)).isEqualTo(1);
    }

    @Test
    void aDuplicateReplyChangesNothing() throws Exception {
        String id = accept("100.00");
        HandleLoanReply.Applied reply = applied(id, "100.00", "0.00");

        loanReplies.handle(reply);
        loanReplies.handle(reply);
        loanReplies.handle(applied(id, "100.00", "0.00"));

        assertThat(payment(id).get("status").asText()).isEqualTo("COMPLETED");
        assertThat(db().count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentCompleted.v1' "
                + "AND payload->>'paymentId' = ?", id)).isEqualTo(1);
        assertThat(db().count("SELECT count(*) FROM inbox WHERE message_id = ?::uuid", reply.messageId().toString()))
                .isEqualTo(1);
    }

    @Test
    void theSweeperResendsAnUnansweredCommandWithTheSameCommandId() throws Exception {
        String id = accept("100.00");
        db().execute("UPDATE payment_sagas SET deadline = now() - interval '1 minute' WHERE payment_id = ?::uuid", id);

        assertThat(sweepSagas.sweep()).isGreaterThanOrEqualTo(1);

        assertThat(db().count("SELECT count(*) FROM payment_sagas WHERE payment_id = ?::uuid AND attempts = 1 "
                + "AND state = 'AWAITING_LOAN'", id)).isEqualTo(1);
        assertThat(db().count("SELECT count(*) FROM outbox WHERE event_type = 'payments.ApplyPaymentToLoan.v1' "
                + "AND payload->>'paymentId' = ?", id)).isEqualTo(2);
        assertThat(db().count("SELECT count(DISTINCT payload->>'commandId') FROM outbox WHERE "
                + "event_type = 'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = ?", id)).isEqualTo(1);
        assertThat(db().count("SELECT count(DISTINCT id) FROM outbox WHERE "
                + "event_type = 'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = ?", id)).isEqualTo(2);
    }

    @Test
    void theSweeperFailsASagaAfterThreeResends() throws Exception {
        String id = accept("100.00");
        for (int i = 0; i < 4; i++) {
            db().execute("UPDATE payment_sagas SET deadline = now() - interval '1 minute' WHERE payment_id = ?::uuid "
                    + "AND state = 'AWAITING_LOAN'", id);
            sweepSagas.sweep();
        }

        assertThat(payment(id).get("status").asText()).isEqualTo("FAILED");
        assertThat(db().count("SELECT count(*) FROM payment_sagas WHERE payment_id = ?::uuid AND state = 'FAILED' "
                + "AND step = 'APPLY_TO_LOAN' AND deadline IS NULL", id)).isEqualTo(1);
        assertThat(db().count("SELECT count(*) FROM outbox WHERE event_type = 'payments.ApplyPaymentToLoan.v1' "
                + "AND payload->>'paymentId' = ?", id)).isEqualTo(4);
        loanReplies.handle(applied(id, "100.00", "0.00"));
        assertThat(payment(id).get("status").asText()).isEqualTo("FAILED");
    }

    @Test
    void badRequestsAreProblemDetails() throws Exception {
        assertThat(post(null, body(LOAN, "1.00")).getStatusCode()).isEqualTo(HttpStatus.BAD_REQUEST);
        ResponseEntity<String> negative = post("neg-" + UUID.randomUUID(), body(LOAN, "-1.00"));
        assertThat(negative.getStatusCode()).isEqualTo(HttpStatus.UNPROCESSABLE_ENTITY);
        assertThat(json(negative).get("code").asText()).isEqualTo("invalid-payment");
        ResponseEntity<String> zero = post("zero-" + UUID.randomUUID(), body(LOAN, "0.00"));
        assertThat(zero.getStatusCode()).isEqualTo(HttpStatus.UNPROCESSABLE_ENTITY);
        ResponseEntity<String> missing = rest.getForEntity("/v1/payments/" + UUID.randomUUID(), String.class);
        assertThat(missing.getStatusCode()).isEqualTo(HttpStatus.NOT_FOUND);
        assertThat(json(missing).get("type").asText()).isEqualTo("/problems/payment-not-found");
    }

    @Test
    void healthEndpointsFollowTheRuntimeContract() {
        for (String path : new String[] {"/health/live", "/health/ready"}) {
            ResponseEntity<String> response = rest.getForEntity(path, String.class);
            assertThat(response.getStatusCode()).as(path).isEqualTo(HttpStatus.OK);
            assertThat(response.getBody()).contains("UP");
        }
    }
}
