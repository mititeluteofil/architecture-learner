package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.bootstrap.contract.ContractFiles;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.test.annotation.DirtiesContext;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;

import java.time.Duration;
import java.time.LocalDate;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * loan-service as the consumer of {@code loan.commands.v1} (ADR-0025): the stub side of payments-service's command
 * contract is sent to the real listener, with the contract's example loan replaced by a real active one.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "loan.messaging.enabled=true", "loan.outbox.relay.interval=PT0.1S",
        "loan.messaging.retry.initial-interval=PT0.05S", "loan.messaging.retry.max-interval=PT0.2S"})
class ApplyPaymentToLoanConsumerContractTest {

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KafkaSupport::bootstrapServers);
    }

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;

    private String activeLoan() throws Exception {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", UUID.randomUUID().toString());
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        ResponseEntity<String> created = rest.postForEntity("/v1/loans", new HttpEntity<>(originate, headers), String.class);
        rest.postForEntity(created.getHeaders().getLocation().toString() + "/activation", null, String.class);
        return mapper.readTree(created.getBody()).get("id").asText();
    }

    @Test
    void theCommandContractIsAppliedAndAnswered() throws Exception {
        String loanId = activeLoan();
        ObjectNode command = (ObjectNode) mapper.readTree(ContractFiles.outputJson(
                ContractFiles.load("payments-service/messaging/apply_payment_to_loan.groovy")));
        command.put("subject", loanId);
        ((ObjectNode) command.get("data")).put("loanId", loanId);
        String commandId = command.get("data").get("commandId").asText();

        KafkaSupport.send("loan.commands.v1", loanId, mapper.writeValueAsString(command));

        List<ConsumerRecord<String, String>> replies = KafkaSupport.consume("loan.replies.v1",
                found -> found.stream().anyMatch(r -> isReplyTo(r, commandId)), Duration.ofSeconds(60));
        JsonNode reply = replies.stream().filter(r -> isReplyTo(r, commandId)).findFirst()
                .map(KafkaSupport::envelope).orElseThrow();
        assertThat(reply.get("type").asText()).isEqualTo("loan.PaymentAppliedToLoan.v1");
        assertThat(reply.get("data").get("loanId").asText()).isEqualTo(loanId);
        assertThat(reply.get("data").get("applied").get("amount").asText()).isEqualTo("400.00");
        assertThat(reply.get("data").get("sagaId").asText()).isEqualTo(command.get("data").get("sagaId").asText());
    }

    private static boolean isReplyTo(ConsumerRecord<String, String> record, String commandId) {
        try {
            return KafkaSupport.envelope(record).get("data").path("commandId").asText().equals(commandId);
        } catch (RuntimeException e) {
            return false;
        }
    }
}
