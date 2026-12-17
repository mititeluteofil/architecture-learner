package dev.architecturelearner.loanservicing.system.contract;

import dev.architecturelearner.loanservicing.system.SystemTestEnvironment;
import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.stubrunner.StubTrigger;
import org.springframework.cloud.contract.stubrunner.spring.AutoConfigureStubRunner;
import org.springframework.cloud.contract.stubrunner.spring.StubRunnerProperties;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.core.ParameterizedTypeReference;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.web.client.RestClient;

import java.time.Duration;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.awaitility.Awaitility.await;

/**
 * Consumer side of loan-service's reply contracts (contracts/scc/loan-messaging): Stub Runner plays loan-service,
 * triggers each reply onto a real {@code loan.replies.v1}, and the real payments-service consumes it. The ids in
 * the stubs are fixed, so the saga they refer to is seeded with the same ids.
 */
@SpringBootTest(classes = KafkaStubConfiguration.class, webEnvironment = SpringBootTest.WebEnvironment.NONE)
@AutoConfigureStubRunner(ids = "dev.architecturelearner.loanservicing:loan-adapter-messaging",
    stubsMode = StubRunnerProperties.StubsMode.CLASSPATH)
class PaymentsConsumesLoanRepliesContractTest {

    private static final ParameterizedTypeReference<Map<String, Object>> JSON = new ParameterizedTypeReference<>() {};
    private static final UUID LOAN = UUID.fromString("0192f3a0-0000-7000-8000-000000000001");
    private static final UUID SAGA = UUID.fromString("11111111-1111-4111-8111-111111111111");
    private static final UUID COMMAND = UUID.fromString("22222222-2222-4222-8222-222222222222");
    private static final UUID PAYMENT = UUID.fromString("33333333-3333-4333-8333-333333333333");

    private static final JdbcClient DB = SystemTestEnvironment.admin();
    private static ConfigurableApplicationContext payments;
    private static RestClient http;

    @Autowired
    StubTrigger trigger;

    @BeforeAll
    static void startPayments() {
        payments = SystemTestEnvironment.startPaymentsService();
        http = RestClient.create("http://localhost:" + SystemTestEnvironment.port(payments));
    }

    @AfterAll
    static void stopPayments() {
        payments.close();
    }

    /** A payment of 150 EUR whose command (id 2222...) was sent and is waiting for loan-service. */
    @BeforeEach
    void seedASagaWaitingForTheLoan() {
        // The stub emits the same envelope id every time it is triggered, so the inbox is emptied as well.
        DB.sql("TRUNCATE payments.refunds, payments.payment_sagas, payments.payments, payments.inbox CASCADE").update();
        DB.sql("""
                INSERT INTO payments.payments (id, loan_id, amount, currency, received_on, idempotency_key,
                                               request_hash, created_at)
                VALUES (?, ?, 150, 'EUR', '2030-01-15', 'seeded', 'hash', now())
                """).param(PAYMENT).param(LOAN).update();
        DB.sql("""
                INSERT INTO payments.payment_sagas (id, payment_id, command_id, state, step, attempts, deadline,
                                                    version, created_at, updated_at)
                VALUES (?, ?, ?, 'AWAITING_LOAN', 'AWAITING_LOAN', 0, now() + interval '1 day', 1, now(), now())
                """).param(SAGA).param(PAYMENT).param(COMMAND).update();
    }

    private Map<String, Object> awaitStatus(String status) {
        await().atMost(Duration.ofSeconds(60)).pollInterval(Duration.ofMillis(300)).untilAsserted(() ->
            assertThat(payment()).containsEntry("status", status));
        return payment();
    }

    private Map<String, Object> payment() {
        return http.get().uri("/v1/payments/" + PAYMENT).retrieve().body(JSON);
    }

    @Test
    void anAppliedReplyWithExcessRefundsTheExcessAndCompletesTheSaga() {
        trigger.trigger("paymentAppliedToLoan");

        Map<String, Object> done = awaitStatus("COMPLETED");

        assertThat(((Map<?, ?>) done.get("applied")).get("amount")).isEqualTo("100.00");
        assertThat(((Map<?, ?>) done.get("excess")).get("amount")).isEqualTo("50.00");
        assertThat(done.get("refunds")).asList().singleElement().satisfies(refund -> {
            Map<?, ?> map = (Map<?, ?>) refund;
            assertThat(map.get("cause")).isEqualTo("EXCESS");
            assertThat(((Map<?, ?>) map.get("amount")).get("amount")).isEqualTo("50.00");
        });
    }

    @Test
    void aRedeliveredReplyDoesNotRefundTwice() {
        trigger.trigger("paymentAppliedToLoan");
        awaitStatus("COMPLETED");

        // Same stub, same envelope id: Kafka delivering the reply again. The inbox makes it a no-op.
        trigger.trigger("paymentAppliedToLoan");

        await().during(Duration.ofSeconds(3)).atMost(Duration.ofSeconds(15)).untilAsserted(() -> {
            assertThat(DB.sql("SELECT count(*) FROM payments.refunds").query(Long.class).single()).isEqualTo(1);
            assertThat(payment()).containsEntry("status", "COMPLETED");
        });
    }

    @Test
    void aRejectedReplyRefundsTheWholePayment() {
        trigger.trigger("paymentRejectedByLoan");

        Map<String, Object> done = awaitStatus("REFUNDED");

        assertThat(done).containsEntry("rejectionReason", "LOAN_CLOSED");
        assertThat(done.get("refunds")).asList().singleElement().satisfies(refund -> {
            Map<?, ?> map = (Map<?, ?>) refund;
            assertThat(map.get("cause")).isEqualTo("REJECTED");
            assertThat(((Map<?, ?>) map.get("amount")).get("amount")).isEqualTo("150.00");
        });
    }
}
