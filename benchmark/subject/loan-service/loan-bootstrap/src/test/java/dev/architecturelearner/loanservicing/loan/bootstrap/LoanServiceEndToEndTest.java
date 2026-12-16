package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import java.time.LocalDate;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class LoanServiceEndToEndTest {

    private static final String BORROWER = "0190a1b2-0000-7000-8000-000000000001";

    @Autowired
    TestRestTemplate http;
    @Autowired
    ObjectMapper json;

    private ResponseEntity<String> send(HttpMethod method, String path, String key, String body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (key != null) {
            headers.set("Idempotency-Key", key);
        }
        return http.exchange(path, method, new HttpEntity<>(body, headers), String.class);
    }

    private JsonNode body(ResponseEntity<String> response) throws Exception {
        return json.readTree(response.getBody());
    }

    private String originate(String key) {
        ResponseEntity<String> created = send(HttpMethod.POST, "/v1/loans", key, originateBody());
        assertThat(created.getStatusCode().value()).isEqualTo(201);
        return created.getHeaders().getLocation().getPath();
    }

    private static String originateBody() {
        return """
                {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                 "annualRatePercent":6,"termMonths":12,"firstDueDate":"%s"}"""
                .formatted(BORROWER, LocalDate.now().plusMonths(1));
    }

    private static String payment(String amount, String currency) {
        return """
                {"amount":{"amount":"%s","currency":"%s"},"receivedOn":"%s"}""".formatted(amount, currency,
                LocalDate.now());
    }

    @Test
    void originateActivatePayAndGet() throws Exception {
        String key = UUID.randomUUID().toString();
        ResponseEntity<String> created = send(HttpMethod.POST, "/v1/loans", key, originateBody());
        assertThat(created.getStatusCode().value()).isEqualTo(201);
        String loan = created.getHeaders().getLocation().getPath();
        assertThat(loan).startsWith("/v1/loans/");
        assertThat(body(created).get("state").asText()).isEqualTo("DRAFT");

        // Replaying the origination returns the same loan and creates no second one.
        ResponseEntity<String> replayed = send(HttpMethod.POST, "/v1/loans", key, originateBody());
        assertThat(replayed.getStatusCode().value()).isEqualTo(201);
        assertThat(replayed.getHeaders().getLocation().getPath()).isEqualTo(loan);

        ResponseEntity<String> activated = send(HttpMethod.POST, loan + "/activation", null, null);
        assertThat(activated.getStatusCode().value()).isEqualTo(200);
        assertThat(body(activated).get("state").asText()).isEqualTo("ACTIVE");

        String payKey = UUID.randomUUID().toString();
        ResponseEntity<String> paid = send(HttpMethod.POST, loan + "/payments", payKey, payment("100.00", "EUR"));
        assertThat(paid.getStatusCode().value()).isEqualTo(200);
        assertThat(body(paid).get("applied").get("amount").asText()).isEqualTo("100.00");

        // A replayed payment answers the same and is applied only once.
        ResponseEntity<String> paidAgain = send(HttpMethod.POST, loan + "/payments", payKey,
                payment("100.00", "EUR"));
        assertThat(paidAgain.getStatusCode().value()).isEqualTo(200);
        assertThat(body(paidAgain).get("paymentId").asText()).isEqualTo(body(paid).get("paymentId").asText());

        ResponseEntity<String> fetched = send(HttpMethod.GET, loan, null, null);
        assertThat(fetched.getStatusCode().value()).isEqualTo(200);
        // 6% on 1200.00 over 12 months: first interest is 6.00, so 94.00 of the 100.00 repays principal, once.
        assertThat(body(fetched).get("outstanding").get("amount").asText()).isEqualTo("1106.00");
        assertThat(body(fetched).get("state").asText()).isEqualTo("ACTIVE");

        ResponseEntity<String> schedule = send(HttpMethod.GET, loan + "/schedule", null, null);
        assertThat(schedule.getStatusCode().value()).isEqualTo(200);
        assertThat(body(schedule).get("installments")).hasSize(12);
        assertThat(body(schedule).get("installments").get(0).get("interestPaid").get("amount").asText())
                .isEqualTo("6.00");
    }

    @Test
    void errorsComeBackAsProblemDetails() throws Exception {
        String loan = originate(UUID.randomUUID().toString());
        String draft = originate(UUID.randomUUID().toString());
        send(HttpMethod.POST, loan + "/activation", null, null);

        ResponseEntity<String> mismatch = send(HttpMethod.POST, loan + "/payments", UUID.randomUUID().toString(),
                payment("10.00", "USD"));
        // No exchange rate is configured, so the mismatch is not converted.
        assertThat(mismatch.getStatusCode().value()).isEqualTo(422);
        assertThat(body(mismatch).get("code").asText()).isEqualTo("currency-mismatch");
        assertThat(body(mismatch).get("type").asText()).isEqualTo("/problems/unprocessable-amount");

        ResponseEntity<String> draftPayment = send(HttpMethod.POST, draft + "/payments",
                UUID.randomUUID().toString(), payment("10.00", "EUR"));
        assertThat(draftPayment.getStatusCode().value()).isEqualTo(409);
        assertThat(body(draftPayment).get("code").asText()).isEqualTo("illegal-transition");

        ResponseEntity<String> unknown = send(HttpMethod.GET, "/v1/loans/0190a1b2-0000-7000-8000-0000000000ff",
                null, null);
        assertThat(unknown.getStatusCode().value()).isEqualTo(404);
        assertThat(body(unknown).get("code").asText()).isEqualTo("loan-not-found");
        assertThat(unknown.getHeaders().getContentType().isCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .isTrue();
    }

    @Test
    void aNumericAmountIsRejected() throws Exception {
        String loan = originate(UUID.randomUUID().toString());
        send(HttpMethod.POST, loan + "/activation", null, null);

        ResponseEntity<String> response = send(HttpMethod.POST, loan + "/payments", UUID.randomUUID().toString(),
                """
                {"amount":{"amount":1250.00,"currency":"EUR"},"receivedOn":"%s"}""".formatted(LocalDate.now()));

        assertThat(response.getStatusCode().value()).isEqualTo(400);
        assertThat(body(response).get("code").asText()).isEqualTo("validation");
    }

    @Test
    void aDelinquencyRunIsAccepted() throws Exception {
        String loan = originate(UUID.randomUUID().toString());
        String loanId = loan.substring(loan.lastIndexOf('/') + 1);
        send(HttpMethod.POST, loan + "/activation", null, null);

        ResponseEntity<String> run = send(HttpMethod.POST, "/v1/delinquency-runs", null,
                "{\"loanId\":\"" + loanId + "\"}");
        assertThat(run.getStatusCode().value()).isEqualTo(202);
        assertThat(run.getBody()).isNull();

        ResponseEntity<String> unknown = send(HttpMethod.POST, "/v1/delinquency-runs", null,
                "{\"loanId\":\"0190a1b2-0000-7000-8000-0000000000ff\"}");
        assertThat(unknown.getStatusCode().value()).isEqualTo(404);
    }
}
