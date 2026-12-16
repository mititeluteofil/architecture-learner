package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import java.time.LocalDate;
import java.util.UUID;

/** The loan API as the tests use it, over real HTTP. */
final class ApiClient {

    static final String BORROWER = "0190a1b2-0000-7000-8000-000000000001";

    private final TestRestTemplate http;
    private final ObjectMapper json = new ObjectMapper();

    ApiClient(TestRestTemplate http) {
        this.http = http;
    }

    ResponseEntity<String> send(HttpMethod method, String path, String key, String body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (key != null) {
            headers.set("Idempotency-Key", key);
        }
        return http.exchange(path, method, new HttpEntity<>(body, headers), String.class);
    }

    JsonNode body(ResponseEntity<String> response) {
        try {
            return json.readTree(response.getBody());
        } catch (Exception e) {
            throw new IllegalStateException("Not JSON: " + response.getBody(), e);
        }
    }

    /** Originates a loan and returns its path, e.g. {@code /v1/loans/<uuid>}. */
    String originate() {
        ResponseEntity<String> created = send(HttpMethod.POST, "/v1/loans", UUID.randomUUID().toString(), """
                {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                 "annualRatePercent":6,"termMonths":12,"firstDueDate":"%s"}"""
                .formatted(BORROWER, LocalDate.now().plusMonths(1)));
        if (created.getStatusCode().value() != 201) {
            throw new IllegalStateException("Origination failed: " + created);
        }
        return created.getHeaders().getLocation().getPath();
    }

    ResponseEntity<String> activate(String loan) {
        return send(HttpMethod.POST, loan + "/activation", null, null);
    }

    ResponseEntity<String> pay(String loan, String key, String amount) {
        return send(HttpMethod.POST, loan + "/payments", key, """
                {"amount":{"amount":"%s","currency":"EUR"},"receivedOn":"%s"}""".formatted(amount, LocalDate.now()));
    }

    ResponseEntity<String> close(String loan) {
        return send(HttpMethod.POST, loan + "/closure", null, null);
    }

    ResponseEntity<String> get(String loan) {
        return send(HttpMethod.GET, loan, null, null);
    }

    static UUID idOf(String loanPath) {
        return UUID.fromString(loanPath.substring(loanPath.lastIndexOf('/') + 1));
    }
}
