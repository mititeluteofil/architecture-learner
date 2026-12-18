package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.Test;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class LoanServiceEndToEndTest {

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;
    @Autowired ApplyPayment applyPayment;

    private ResponseEntity<String> post(String path, String key, String body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (key != null) {
            headers.set("Idempotency-Key", key);
        }
        return rest.postForEntity(path, new HttpEntity<>(body, headers), String.class);
    }

    private JsonNode json(ResponseEntity<String> response) throws Exception {
        return mapper.readTree(response.getBody());
    }

    @Test
    void originateActivatePayAndGet() throws Exception {
        // ACTIVE since "today" in UTC; the first installment is due a month from now, so no payment is late.
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        ResponseEntity<String> created = post("/v1/loans", "originate-1", originate);
        assertThat(created.getStatusCode()).isEqualTo(HttpStatus.CREATED);
        String location = created.getHeaders().getLocation().toString();
        String loanId = json(created).get("id").asText();
        assertThat(location).isEqualTo("/v1/loans/" + loanId);
        assertThat(json(created).get("state").asText()).isEqualTo("DRAFT");

        ResponseEntity<String> replayed = post("/v1/loans", "originate-1", originate);
        assertThat(replayed.getStatusCode()).isEqualTo(HttpStatus.CREATED);
        assertThat(json(replayed).get("id").asText()).isEqualTo(loanId);

        ResponseEntity<String> activated = post(location + "/activation", null, null);
        assertThat(activated.getStatusCode()).isEqualTo(HttpStatus.OK);
        assertThat(json(activated).get("state").asText()).isEqualTo("ACTIVE");

        // P6: the HTTP route is gone (410); payments reach the loan through the command handler's use case.
        String payment = "{\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"}}";
        ResponseEntity<String> gone = post(location + "/payments", "pay-1", payment);
        assertThat(gone.getStatusCode()).isEqualTo(HttpStatus.GONE);
        assertThat(json(gone).get("type").asText()).isEqualTo("/problems/payments-moved");
        assertThat(json(gone).get("code").asText()).isEqualTo("payments-moved");

        var applied = applyPayment.execute(new ApplyPayment.Command(new LoanId(UUID.fromString(loanId)),
                PaymentId.newId(), new Money(new BigDecimal("400.00"), Currency.getInstance("EUR"))));
        assertThat(applied.applied().amount()).isEqualByComparingTo("400.00");

        JsonNode loan = json(rest.getForEntity(location, String.class));
        assertThat(loan.get("principal").get("amount").asText()).isEqualTo("1000.00");
        // Applied once: 1000.00 minus 383.30 of principal paid (the rest of the 400.00 is interest).
        assertThat(loan.get("outstanding").get("amount").asText()).isEqualTo("616.70");

        JsonNode schedule = json(rest.getForEntity(location + "/schedule", String.class));
        assertThat(schedule.get("installments")).hasSize(3);
    }

    @Test
    void unknownLoanIsAProblemDetail() throws Exception {
        ResponseEntity<String> response = rest.getForEntity("/v1/loans/" + "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b",
                String.class);
        assertThat(response.getStatusCode()).isEqualTo(HttpStatus.NOT_FOUND);
        assertThat(json(response).get("type").asText()).isEqualTo("/problems/loan-not-found");
    }

    @Test
    void healthEndpointsFollowTheRuntimeContract() {
        for (String path : new String[] {"/health/live", "/health/ready"}) {
            ResponseEntity<String> response = rest.getForEntity(path, String.class);
            assertThat(response.getStatusCode()).as(path).isEqualTo(HttpStatus.OK);
            assertThat(response.getBody()).contains("UP");
        }
    }
}
