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

        Map<String, Object> payment = Map.of("amount", Map.of("amount", "100.00", "currency", "EUR"));
        ResponseEntity<Map<String, Object>> paid = send(HttpMethod.POST, "/v1/loans/" + id + "/payments", "pay-1", payment);
        assertThat(paid.getStatusCode().value()).isEqualTo(200);
        Map<String, Object> applied = (Map<String, Object>) paid.getBody().get("applied");
        assertThat(applied).containsEntry("amount", "100.00");

        ResponseEntity<Map<String, Object>> loan = send(HttpMethod.GET, "/v1/loans/" + id, null, null);
        Map<String, Object> afterPayment = (Map<String, Object>) loan.getBody().get("outstandingBalance");

        // Replaying the payment returns the stored response and does not apply it twice.
        ResponseEntity<Map<String, Object>> replay = send(HttpMethod.POST, "/v1/loans/" + id + "/payments", "pay-1", payment);
        assertThat(replay.getStatusCode().value()).isEqualTo(200);
        assertThat(replay.getBody()).isEqualTo(paid.getBody());
        ResponseEntity<Map<String, Object>> afterReplay = send(HttpMethod.GET, "/v1/loans/" + id, null, null);
        assertThat(afterReplay.getBody().get("outstandingBalance")).isEqualTo(afterPayment);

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
