package dev.architecturelearner.loanservicing.loan;

import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.core.ParameterizedTypeReference;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import java.time.LocalDate;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class LoanServiceEndToEndTest {

    private static final ParameterizedTypeReference<Map<String, Object>> JSON = new ParameterizedTypeReference<>() {};

    @Autowired
    TestRestTemplate http;

    @Test
    @SuppressWarnings("unchecked")
    void originateActivatePayGet() {
        Map<String, Object> origination = Map.of(
            "borrowerId", UUID.randomUUID().toString(),
            "principal", Map.of("amount", "1000.00", "currency", "EUR"),
            "annualInterestRatePercent", 6,
            "termMonths", 12,
            "firstDueDate", LocalDate.now().plusMonths(1).toString());

        ResponseEntity<Map<String, Object>> created = send(HttpMethod.POST, "/v1/loans", "orig-1", origination);
        assertThat(created.getStatusCode().value()).isEqualTo(201);
        String id = (String) created.getBody().get("id");
        assertThat(created.getHeaders().getLocation()).hasToString("/v1/loans/" + id);
        assertThat(created.getBody()).containsEntry("state", "DRAFT");

        ResponseEntity<Map<String, Object>> activated = send(HttpMethod.POST, "/v1/loans/" + id + "/activation", null, null);
        assertThat(activated.getStatusCode().value()).isEqualTo(200);
        assertThat(activated.getBody()).containsEntry("state", "ACTIVE");

        // Payments moved to payments-service (P6): the old endpoint answers 410 and points there.
        Map<String, Object> payment = Map.of("amount", Map.of("amount", "100.00", "currency", "EUR"));
        ResponseEntity<Map<String, Object>> gone = send(HttpMethod.POST, "/v1/loans/" + id + "/payments", "pay-1", payment);
        assertThat(gone.getStatusCode().value()).isEqualTo(410);
        assertThat(gone.getBody()).containsEntry("alternate", "/v1/payments").containsEntry("code", "gone");

        ResponseEntity<Map<String, Object>> loan = send(HttpMethod.GET, "/v1/loans/" + id, null, null);
        Map<String, Object> balance = (Map<String, Object>) loan.getBody().get("outstandingBalance");
        assertThat(balance).containsEntry("currency", "EUR");

        ResponseEntity<Map<String, Object>> schedule = send(HttpMethod.GET, "/v1/loans/" + id + "/schedule", null, null);
        assertThat(schedule.getStatusCode().value()).isEqualTo(200);
        assertThat((java.util.List<?>) schedule.getBody().get("installments")).hasSize(12);
    }

    private ResponseEntity<Map<String, Object>> send(HttpMethod method, String path, String key, Object body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (key != null) {
            headers.set("Idempotency-Key", key);
        }
        return http.exchange(path, method, new HttpEntity<>(body, headers), JSON);
    }
}
