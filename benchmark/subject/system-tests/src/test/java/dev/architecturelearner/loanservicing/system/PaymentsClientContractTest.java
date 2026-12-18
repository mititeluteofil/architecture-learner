package dev.architecturelearner.loanservicing.system;

import com.fasterxml.jackson.databind.JsonNode;
import com.sun.net.httpserver.HttpServer;
import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.Test;
import org.springframework.cloud.contract.spec.Contract;
import org.springframework.cloud.contract.verifier.util.ContractVerifierDslConverter;
import org.springframework.cloud.contract.verifier.util.MapConverter;

import java.io.File;
import java.net.InetSocketAddress;
import java.nio.file.Path;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * The consumer side of payments-service's HTTP contracts (ADR-0025): a stub server answers exactly what the contracts'
 * responses say (the stub side of every dynamic value), and the client must work against it. The contracts are
 * the same files the producer's generated tests verify.
 */
class PaymentsClientContractTest {

    private static final Path HTTP = Path.of(System.getProperty("basedir", ".")).resolve("../contracts/scc/payments-service/http")
            .toAbsolutePath().normalize();

    private static HttpServer server;
    private static PaymentsClient client;

    @BeforeAll
    static void startStub() throws Exception {
        List<Contract> contracts = java.util.Arrays.stream(HTTP.toFile().listFiles((d, n) -> n.endsWith(".groovy")))
                .flatMap(f -> ContractVerifierDslConverter.convertAsCollection(f.getParentFile(), f).stream()).toList();
        server = HttpServer.create(new InetSocketAddress("localhost", 0), 0);
        server.createContext("/", exchange -> {
            String method = exchange.getRequestMethod();
            String path = exchange.getRequestURI().getPath();
            exchange.getRequestBody().readAllBytes();
            Contract match = contracts.stream().filter(c -> c.getRequest().getMethod().getClientValue().toString().equals(method)
                    && c.getRequest().getUrl().getClientValue().toString().equals(path)
                    && sameKey(c, exchange.getRequestHeaders().getFirst("Idempotency-Key"))).findFirst().orElse(null);
            if (match == null) {
                exchange.sendResponseHeaders(404, -1);
                exchange.close();
                return;
            }
            var response = match.getResponse();
            byte[] body = response.getBody() == null ? new byte[0]
                    : Http.MAPPER.writeValueAsBytes(MapConverter.getStubSideValues(response.getBody().getClientValue()));
            if (response.getHeaders() != null) {
                response.getHeaders().getEntries().forEach(h -> exchange.getResponseHeaders()
                        .add(h.getName(), String.valueOf(MapConverter.getStubSideValues(h.getClientValue()))));
            }
            exchange.sendResponseHeaders(Integer.parseInt(response.getStatus().getClientValue().toString()),
                    body.length == 0 ? -1 : body.length);
            if (body.length > 0) {
                exchange.getResponseBody().write(body);
            }
            exchange.close();
        });
        server.start();
        client = new PaymentsClient("http://localhost:" + server.getAddress().getPort());
    }

    /** Two contracts share POST /v1/payments; their requests differ by Idempotency-Key. */
    private static boolean sameKey(Contract contract, String sent) {
        if (contract.getRequest().getHeaders() == null) {
            return true;
        }
        return contract.getRequest().getHeaders().getEntries().stream()
                .filter(h -> h.getName().equals("Idempotency-Key"))
                .allMatch(h -> String.valueOf(h.getClientValue()).equals(sent));
    }

    @AfterAll
    static void stopStub() {
        server.stop(0);
    }

    private static String contractBody(String file) {
        File f = HTTP.resolve(file).toFile();
        Contract contract = ContractVerifierDslConverter.convertAsCollection(f.getParentFile(), f).iterator().next();
        try {
            return Http.MAPPER.writeValueAsString(MapConverter.getStubSideValues(contract.getRequest().getBody().getClientValue()));
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }

    @Test
    void aPaymentIsAcceptedWithALocationAndTheAwaitingLoanStatus() throws Exception {
        var accepted = client.submit("contract-key-1", contractBody("post_payment_accepted.groovy"));

        assertThat(accepted.status()).isEqualTo("AWAITING_LOAN");
        assertThat(accepted.location()).startsWith("/v1/payments/");
        assertThat(accepted.id()).isNotBlank();
    }

    @Test
    void aCompletedPaymentIsRead() throws Exception {
        JsonNode payment = client.find("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c").orElseThrow();

        assertThat(payment.get("status").asText()).isEqualTo("COMPLETED");
    }

    @Test
    void anUnknownPaymentIsNotFound() throws Exception {
        assertThat(client.find("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a99")).isEmpty();
    }

    @Test
    void aNegativeAmountIsAProblem() throws Exception {
        assertThat(client.submitStatus("contract-key-2", contractBody("post_payment_negative_amount.groovy")))
                .isEqualTo(422);
    }

}
