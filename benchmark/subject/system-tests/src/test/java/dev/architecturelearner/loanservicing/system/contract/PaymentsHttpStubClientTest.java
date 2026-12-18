package dev.architecturelearner.loanservicing.system.contract;

import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.stubrunner.StubFinder;
import org.springframework.cloud.contract.stubrunner.spring.AutoConfigureStubRunner;
import org.springframework.cloud.contract.stubrunner.spring.StubRunnerProperties;
import org.springframework.context.annotation.Configuration;

import java.time.LocalDate;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/**
 * Consumer side of payments-service's HTTP contracts (contracts/scc/payments-http): the client talks to WireMock
 * stubs that Stub Runner serves from the producer's generated stubs. If the producer changes the API without
 * changing the contract, its own generated tests fail; if the contract changes, these fail.
 */
@SpringBootTest(classes = PaymentsHttpStubClientTest.Empty.class, webEnvironment = SpringBootTest.WebEnvironment.NONE)
@AutoConfigureStubRunner(ids = "dev.architecturelearner.loanservicing:payments-adapter-web",
    stubsMode = StubRunnerProperties.StubsMode.CLASSPATH)
class PaymentsHttpStubClientTest {

    @Configuration(proxyBeanMethods = false)
    static class Empty {
    }

    private static final UUID LOAN = UUID.fromString("0192f3a0-0000-7000-8000-000000000001");
    private static final UUID PAYMENT = UUID.fromString("33333333-3333-4333-8333-333333333333");

    @Autowired
    StubFinder stubs;

    private PaymentsClient client() {
        return new PaymentsClient(stubs.findStubUrl("payments-adapter-web").toString());
    }

    @Test
    void receivingAPaymentIsAcceptedAndWaitsForTheLoan() {
        Map<String, Object> payment = client().receive(LOAN, "150.00", "EUR", LocalDate.parse("2030-01-15"),
            "pay-key-1");

        assertThat(payment).containsEntry("id", PAYMENT.toString()).containsEntry("status", "AWAITING_LOAN")
            .containsEntry("loanId", LOAN.toString());
        assertThat(((Map<?, ?>) payment.get("amount")).get("amount")).isEqualTo("150.00");
    }

    @Test
    void anOverpaidPaymentShowsWhatWasAppliedAndRefunded() {
        Map<String, Object> payment = client().find(PAYMENT).orElseThrow();

        assertThat(payment).containsEntry("status", "COMPLETED");
        assertThat(((Map<?, ?>) payment.get("excess")).get("amount")).isEqualTo("50.00");
        assertThat(payment.get("refunds")).asList().singleElement().satisfies(refund ->
            assertThat(((Map<?, ?>) refund).get("status")).isEqualTo("ISSUED"));
    }

    @Test
    void anUnknownPaymentIsEmpty() {
        assertThat(client().find(UUID.fromString("99999999-9999-4999-8999-999999999999"))).isEmpty();
    }

    @Test
    void aPaymentOfZeroIsRejectedWithTheProblemBody() {
        assertThatThrownBy(() -> client().receive(LOAN, "0.00", "EUR", LocalDate.parse("2030-01-15"), "pay-key-zero"))
            .isInstanceOfSatisfying(PaymentsClient.Rejected.class, rejected ->
                assertThat(rejected.problem()).containsEntry("code", "invalid-payment")
                    .containsEntry("type", "/problems/unprocessable-payment"));
    }
}
