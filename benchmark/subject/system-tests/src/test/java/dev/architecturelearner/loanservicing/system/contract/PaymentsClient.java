package dev.architecturelearner.loanservicing.system.contract;

import org.springframework.core.ParameterizedTypeReference;
import org.springframework.http.MediaType;
import org.springframework.web.client.HttpClientErrorException;
import org.springframework.web.client.RestClient;

import java.time.LocalDate;
import java.util.Map;
import java.util.Optional;
import java.util.UUID;

/**
 * A small client of payments-service's HTTP API, the kind a CLI would be built from. The consumer contract test runs
 * it against Stub Runner's stub of the real service.
 */
final class PaymentsClient {

    private static final ParameterizedTypeReference<Map<String, Object>> JSON = new ParameterizedTypeReference<>() {};

    /** The service refused the request; {@code problem} is its RFC 9457 body. */
    static final class Rejected extends RuntimeException {
        private final Map<String, Object> problem;

        Rejected(Map<String, Object> problem) {
            super(String.valueOf(problem.get("detail")));
            this.problem = problem;
        }

        Map<String, Object> problem() {
            return problem;
        }
    }

    private final RestClient http;

    PaymentsClient(String baseUrl) {
        this.http = RestClient.create(baseUrl);
    }

    Map<String, Object> receive(UUID loanId, String amount, String currency, LocalDate receivedOn, String key) {
        try {
            return http.post().uri("/v1/payments").header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON)
                .body(Map.of("loanId", loanId.toString(), "amount", Map.of("amount", amount, "currency", currency),
                    "receivedOn", receivedOn.toString()))
                .retrieve().body(JSON);
        } catch (HttpClientErrorException.UnprocessableEntity e) {
            throw new Rejected(e.getResponseBodyAs(JSON));
        }
    }

    Optional<Map<String, Object>> find(UUID paymentId) {
        try {
            return Optional.ofNullable(http.get().uri("/v1/payments/" + paymentId).retrieve().body(JSON));
        } catch (HttpClientErrorException.NotFound e) {
            return Optional.empty();
        }
    }
}
