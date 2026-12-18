package dev.architecturelearner.loanservicing.system;

import com.fasterxml.jackson.databind.JsonNode;

import java.net.http.HttpResponse;
import java.util.Optional;

/** What a caller of payments-service's HTTP API needs; the consumer side of the HTTP contracts (ADR-0025). */
final class PaymentsClient {

    private final String baseUrl;

    PaymentsClient(String baseUrl) {
        this.baseUrl = baseUrl;
    }

    record Accepted(String id, String location, String status) {}

    Accepted submit(String idempotencyKey, String body) throws Exception {
        HttpResponse<String> response = Http.send("POST", baseUrl + "/v1/payments", body, idempotencyKey);
        if (response.statusCode() != 202) {
            throw new IllegalStateException("payment refused: " + response.statusCode() + " " + response.body());
        }
        JsonNode json = Http.json(response);
        return new Accepted(json.get("id").asText(), response.headers().firstValue("Location").orElseThrow(),
                json.get("status").asText());
    }

    Optional<JsonNode> find(String paymentId) throws Exception {
        HttpResponse<String> response = Http.send("GET", baseUrl + "/v1/payments/" + paymentId, null, null);
        return response.statusCode() == 404 ? Optional.empty() : Optional.of(Http.json(response));
    }

    int submitStatus(String idempotencyKey, String body) throws Exception {
        return Http.send("POST", baseUrl + "/v1/payments", body, idempotencyKey).statusCode();
    }
}
