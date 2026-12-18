package dev.architecturelearner.loanservicing.payments.adapter.web.contract;

import org.junit.jupiter.api.Test;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.stubrunner.spring.AutoConfigureStubRunner;
import org.springframework.cloud.contract.stubrunner.spring.StubRunnerProperties.StubsMode;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;
import org.springframework.web.client.RestClient;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * A consumer of the payments API (a CLI or another service) runs against the WireMock stubs built from the same
 * contracts the controller is verified against (ADR-0025).
 */
@SpringBootTest(classes = PaymentsApiStubClientTest.NoApp.class, webEnvironment = SpringBootTest.WebEnvironment.NONE)
@AutoConfigureStubRunner(ids = "dev.architecturelearner.loanservicing:payments-adapter-web:+:stubs:18089",
        stubsMode = StubsMode.CLASSPATH)
class PaymentsApiStubClientTest {

    @org.springframework.boot.autoconfigure.EnableAutoConfiguration
    @org.springframework.context.annotation.Configuration
    static class NoApp {
    }

    private final RestClient client = RestClient.builder().baseUrl("http://localhost:18089").build();

    @Test
    void aPaymentIsAcceptedByTheStub() {
        var response = client.post().uri("/v1/payments")
                .contentType(MediaType.APPLICATION_JSON)
                .header("Idempotency-Key", "0190a1b2-0000-7000-8000-0000000000a1")
                .body("""
                        {"loanId":"0190a1b2-0000-7000-8000-0000000000c1","amount":{"amount":"100.00","currency":"EUR"},\
                        "receivedOn":"2026-03-01"}""")
                .retrieve().toEntity(String.class);

        assertThat(response.getStatusCode()).isEqualTo(HttpStatus.ACCEPTED);
        assertThat(response.getBody()).contains("AWAITING_LOAN", "0190a1b2-0000-7000-8000-0000000000b1");
    }

    @Test
    void aKnownPaymentIsReadFromTheStub() {
        var body = client.get().uri("/v1/payments/0190a1b2-0000-7000-8000-0000000000b2")
                .retrieve().body(String.class);

        assertThat(body).contains("COMPLETED");
    }
}
