package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/** The loan API as the tests use it, over real HTTP. */
final class ApiClient {

    static final String BORROWER = "0190a1b2-0000-7000-8000-000000000001";

    private final TestRestTemplate http;
    private final ApplyPayment applyPayment;
    private final ObjectMapper json = new ObjectMapper();

    ApiClient(TestRestTemplate http) {
        this(http, null);
    }

    /** With an {@code ApplyPayment}, {@link #pay} can apply payments: there is no HTTP endpoint for it any more. */
    ApiClient(TestRestTemplate http, ApplyPayment applyPayment) {
        this.http = http;
        this.applyPayment = applyPayment;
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

    ResponseEntity<String> activate(String loan, String key) {
        return send(HttpMethod.POST, loan + "/activation", key, null);
    }

    /**
     * Applies a payment through the {@code ApplyPayment} use case, in-process: payments reach loan-service over Kafka
     * (ADR-0023) and its HTTP endpoint answers 410.
     */
    PaymentApplication pay(String loan, String amount) {
        return applyPayment.handle(new ApplyPayment.Command(new LoanId(idOf(loan)), new PaymentId(UUID.randomUUID()),
                new Money(new BigDecimal(amount), Currency.getInstance("EUR")), LocalDate.now()));
    }

    ResponseEntity<String> runDelinquency(String loan, String key) {
        return send(HttpMethod.POST, "/v1/delinquency-runs", key, "{\"loanId\":\"" + idOf(loan) + "\"}");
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
