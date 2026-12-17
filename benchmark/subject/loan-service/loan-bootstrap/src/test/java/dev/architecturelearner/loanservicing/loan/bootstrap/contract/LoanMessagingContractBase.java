package dev.architecturelearner.loanservicing.loan.bootstrap.contract;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.ApplyPaymentCommandListener;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxRelay;
import dev.architecturelearner.loanservicing.loan.bootstrap.LoanServiceApplication;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.cloud.contract.verifier.messaging.boot.AutoConfigureMessageVerifier;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;

import java.time.LocalDate;
import java.util.UUID;

/**
 * Producer side of the messaging contracts loan-service owns, its replies on {@code loan.replies.v1} (ADR-0025): the
 * real application, Postgres and Kafka. A trigger hands a command to the real listener and runs the real outbox
 * relay; the verifier then reads what reached the topic.
 */
@SpringBootTest(classes = {LoanServiceApplication.class, ContractMessagingConfiguration.class},
        webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
@AutoConfigureMessageVerifier
public abstract class LoanMessagingContractBase {

    private static final String BORROWER = "0190a1b2-0000-7000-8000-000000000001";
    private static final ObjectMapper JSON = new ObjectMapper();

    @Autowired
    KafkaContractMessaging kafka;
    @Autowired
    ApplyPaymentCommandListener listener;
    @Autowired
    OutboxRelay relay;
    @Autowired
    TestRestTemplate rest;

    @BeforeEach
    void markTheEndOfTheReplyTopic() {
        kafka.mark("loan.replies.v1");
    }

    /** {@code triggeredBy('paymentApplied()')}: a payment for an active loan is applied. */
    public void paymentApplied() throws Exception {
        listener.onMessage(command(activeLoan()));
        relay.poll();
    }

    /** {@code triggeredBy('paymentForUnknownLoan()')}: nobody knows this loan, so the payment is rejected. */
    public void paymentForUnknownLoan() throws Exception {
        listener.onMessage(command("0190a1b2-0000-7000-8000-0000000000c1"));
        relay.poll();
    }

    private String activeLoan() throws Exception {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        headers.set("Idempotency-Key", UUID.randomUUID().toString());
        var created = rest.postForEntity("/v1/loans", new HttpEntity<>("""
                {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                 "annualRatePercent":6,"termMonths":12,"firstDueDate":"%s"}"""
                .formatted(BORROWER, LocalDate.now().plusMonths(1)), headers), String.class);
        String id = JSON.readTree(created.getBody()).get("id").asText();
        rest.postForEntity("/v1/loans/" + id + "/activation", null, String.class);
        return id;
    }

    /** What payments-service sends: the envelope, with the command in {@code data}. */
    private static String command(String loanId) throws Exception {
        ObjectNode envelope = JSON.createObjectNode();
        envelope.put("id", UUID.randomUUID().toString());
        envelope.put("type", "loan.ApplyPaymentToLoan.v1");
        envelope.put("source", "/payments-service");
        envelope.put("subject", loanId);
        envelope.put("time", "2026-03-01T10:00:00Z");
        ObjectNode data = envelope.putObject("data");
        data.put("commandId", UUID.randomUUID().toString());
        data.put("sagaId", UUID.randomUUID().toString());
        data.put("paymentId", UUID.randomUUID().toString());
        data.put("loanId", loanId);
        data.putObject("amount").put("amount", "100.00").put("currency", "EUR");
        data.put("receivedOn", LocalDate.now().toString());
        return JSON.writeValueAsString(envelope);
    }
}
