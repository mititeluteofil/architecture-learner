package dev.architecturelearner.loanservicing.payments.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.payments.bootstrap.contract.ContractFiles;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;
import org.springframework.test.annotation.DirtiesContext;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;

import java.time.Duration;
import java.util.UUID;
import java.util.function.BooleanSupplier;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * payments-service as the consumer of {@code loan.replies.v1} (ADR-0025): the stub side of the loan-service's reply
 * contracts is fed to the real listener, with the ids of a real saga put in place of the contract's examples.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        PaymentsServiceApplication.CONFIG_NAME, "payments.messaging.enabled=true",
        "payments.sagas.scheduling.enabled=true", "payments.sagas.refund-interval=PT0.2S", "payments.outbox.relay.interval=PT0.1S"})
class LoanRepliesConsumerContractTest {

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KafkaSupport::bootstrapServers);
    }

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;

    private JsonNode accept(String loanId, String amount) throws Exception {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", UUID.randomUUID().toString());
        String body = "{\"loanId\":\"" + loanId + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}";
        return mapper.readTree(rest.postForEntity("/v1/payments", new HttpEntity<>(body, headers), String.class).getBody());
    }

    private String status(String paymentId) throws Exception {
        return mapper.readTree(rest.getForObject("/v1/payments/" + paymentId, String.class)).get("status").asText();
    }

    private void awaitStatus(String paymentId, String expected) throws Exception {
        BooleanSupplier reached = () -> {
            try {
                return expected.equals(status(paymentId));
            } catch (Exception e) {
                return false;
            }
        };
        long deadline = System.nanoTime() + Duration.ofSeconds(60).toNanos();
        while (!reached.getAsBoolean() && System.nanoTime() < deadline) {
            Thread.sleep(100);
        }
        assertThat(status(paymentId)).isEqualTo(expected);
    }

    /** The contract's example reply, addressed to the saga whose command was just sent. */
    private String reply(String contract, JsonNode command, String loanId) throws Exception {
        ObjectNode body = (ObjectNode) mapper.readTree(ContractFiles.outputJson(ContractFiles.load(contract)));
        body.put("id", UUID.randomUUID().toString());
        body.put("subject", loanId);
        ObjectNode data = (ObjectNode) body.get("data");
        for (String id : new String[] {"sagaId", "commandId", "paymentId", "loanId"}) {
            data.put(id, command.get("data").get(id).asText());
        }
        return mapper.writeValueAsString(body);
    }

    private JsonNode commandFor(String paymentId) {
        var records = KafkaSupport.consume("loan.commands.v1",
                found -> found.stream().anyMatch(r -> paymentOf(r).equals(paymentId)), Duration.ofSeconds(60));
        return records.stream().filter(r -> paymentOf(r).equals(paymentId)).findFirst().map(KafkaSupport::envelope)
                .orElseThrow();
    }

    private static String paymentOf(org.apache.kafka.clients.consumer.ConsumerRecord<String, String> record) {
        try {
            return KafkaSupport.envelope(record).get("data").path("paymentId").asText();
        } catch (RuntimeException e) {
            return "";
        }
    }

    @Test
    void theAppliedReplyContractCompletesTheSagaAndRefundsTheExcess() throws Exception {
        String loan = UUID.randomUUID().toString();
        // the contract's example: 350.00 applied, 50.00 excess, so a payment of 400.00
        String paymentId = accept(loan, "400.00").get("id").asText();
        JsonNode command = commandFor(paymentId);

        KafkaSupport.send("loan.replies.v1", loan,
                reply("loan-service/messaging/payment_applied_to_loan.groovy", command, loan));

        awaitStatus(paymentId, "COMPLETED");
    }

    @Test
    void theRejectedReplyContractCompensatesTheSaga() throws Exception {
        String loan = UUID.randomUUID().toString();
        String paymentId = accept(loan, "100.00").get("id").asText();
        JsonNode command = commandFor(paymentId);

        KafkaSupport.send("loan.replies.v1", loan,
                reply("loan-service/messaging/payment_rejected_by_loan.groovy", command, loan));

        awaitStatus(paymentId, "REFUNDED");
    }
}
