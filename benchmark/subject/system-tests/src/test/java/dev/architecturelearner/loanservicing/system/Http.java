package dev.architecturelearner.loanservicing.system;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.time.Duration;
import java.time.LocalDate;
import java.util.UUID;
import java.util.function.BooleanSupplier;

/** The two services' HTTP APIs, as a client sees them. */
final class Http {

    static final ObjectMapper MAPPER = new ObjectMapper();
    private static final HttpClient CLIENT = HttpClient.newHttpClient();

    private Http() {}

    static HttpResponse<String> send(String method, String url, String body, String idempotencyKey) throws Exception {
        HttpRequest.Builder request = HttpRequest.newBuilder(URI.create(url)).timeout(Duration.ofSeconds(30))
                .header("Content-Type", "application/json");
        if (idempotencyKey != null) {
            request.header("Idempotency-Key", idempotencyKey);
        }
        request.method(method, body == null ? HttpRequest.BodyPublishers.noBody()
                : HttpRequest.BodyPublishers.ofString(body));
        return CLIENT.send(request.build(), HttpResponse.BodyHandlers.ofString());
    }

    static JsonNode json(HttpResponse<String> response) throws Exception {
        return MAPPER.readTree(response.body());
    }

    /** Originates and activates a loan of 1000.00 EUR over three months; returns its id. */
    static String activeLoan(int loanPort) throws Exception {
        String base = "http://localhost:" + loanPort;
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        HttpResponse<String> created = send("POST", base + "/v1/loans", originate, UUID.randomUUID().toString());
        String id = json(created).get("id").asText();
        send("POST", base + "/v1/loans/" + id + "/activation", null, null);
        return id;
    }

    static String draftLoan(int loanPort) throws Exception {
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        return json(send("POST", "http://localhost:" + loanPort + "/v1/loans", originate, UUID.randomUUID().toString()))
                .get("id").asText();
    }

    static String outstanding(int loanPort, String loanId) throws Exception {
        return json(send("GET", "http://localhost:" + loanPort + "/v1/loans/" + loanId, null, null))
                .get("outstanding").get("amount").asText();
    }

    static String pay(int paymentsPort, String loanId, String amount) throws Exception {
        String body = "{\"loanId\":\"" + loanId + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}";
        HttpResponse<String> response = send("POST", "http://localhost:" + paymentsPort + "/v1/payments", body,
                UUID.randomUUID().toString());
        if (response.statusCode() != 202) {
            throw new AssertionError("expected 202, got " + response.statusCode() + ": " + response.body());
        }
        return json(response).get("id").asText();
    }

    static String status(int paymentsPort, String paymentId) throws Exception {
        return json(send("GET", "http://localhost:" + paymentsPort + "/v1/payments/" + paymentId, null, null))
                .get("status").asText();
    }

    static boolean await(Duration timeout, BooleanSupplier condition) throws InterruptedException {
        long deadline = System.nanoTime() + timeout.toNanos();
        while (System.nanoTime() < deadline) {
            if (condition.getAsBoolean()) {
                return true;
            }
            Thread.sleep(100);
        }
        return condition.getAsBoolean();
    }

    static boolean awaitStatus(int paymentsPort, String paymentId, String expected) throws InterruptedException {
        return await(Duration.ofSeconds(90), () -> {
            try {
                return expected.equals(status(paymentsPort, paymentId));
            } catch (Exception e) {
                return false;
            }
        });
    }
}
