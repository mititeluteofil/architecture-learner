package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.ResponseEntity;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * ADR-0020: the loan and its events are written together or not at all. Each failure is a real database error,
 * made by a temporary constraint that rejects exactly one kind of row, with the real wiring over HTTP.
 */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class AtomicityTest {

    @Autowired
    TestRestTemplate rest;
    @Autowired
    JdbcClient jdbc;

    private long outboxRows(UUID loanId, String type) {
        return jdbc.sql("SELECT count(*) FROM outbox WHERE aggregate_id = :id AND event_type = :type")
                .param("id", loanId).param("type", type).query(Long.class).single();
    }

    private void withConstraint(String table, String name, String check, Runnable body) {
        // NOT VALID: existing rows are not checked, new and updated rows are.
        jdbc.sql("ALTER TABLE " + table + " ADD CONSTRAINT " + name + " CHECK (" + check + ") NOT VALID").update();
        try {
            body.run();
        } finally {
            jdbc.sql("ALTER TABLE " + table + " DROP CONSTRAINT " + name).update();
        }
    }

    @Test
    void ifTheSaveFailsNoOutboxRowIsWritten() {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        UUID id = ApiClient.idOf(loan);

        withConstraint("loans", "reject_active", "state <> 'ACTIVE'", () -> {
            ResponseEntity<String> response = api.activate(loan);
            assertThat(response.getStatusCode().is5xxServerError()).isTrue();
        });

        assertThat(outboxRows(id, "loan.LoanActivated.v1")).isZero();
        assertThat(outboxRows(id, "loan.LoanOriginated.v1")).isEqualTo(1);
        assertThat(api.body(api.get(loan)).get("state").asText()).isEqualTo("DRAFT");
    }

    @Test
    void ifTheOutboxInsertFailsTheLoanIsNotSaved() {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        UUID id = ApiClient.idOf(loan);

        withConstraint("outbox", "reject_activated", "event_type <> 'loan.LoanActivated.v1'", () -> {
            ResponseEntity<String> response = api.activate(loan);
            assertThat(response.getStatusCode().is5xxServerError()).isTrue();
        });

        assertThat(api.body(api.get(loan)).get("state").asText()).as("loan state after the rollback")
                .isEqualTo("DRAFT");
        assertThat(jdbc.sql("SELECT version FROM loans WHERE id = :id").param("id", id).query(Long.class).single())
                .isEqualTo(1);
        assertThat(outboxRows(id, "loan.LoanActivated.v1")).isZero();

        // Once the fault is gone the same request succeeds: nothing was left half done.
        assertThat(api.activate(loan).getStatusCode().value()).isEqualTo(200);
        assertThat(outboxRows(id, "loan.LoanActivated.v1")).isEqualTo(1);
    }

    @Test
    void aRejectedOriginationLeavesNeitherLoanNorEvents() {
        ApiClient api = new ApiClient(rest);
        long loansBefore = jdbc.sql("SELECT count(*) FROM loans").query(Long.class).single();
        long outboxBefore = jdbc.sql("SELECT count(*) FROM outbox").query(Long.class).single();

        ResponseEntity<String> response = api.send(org.springframework.http.HttpMethod.POST, "/v1/loans",
                UUID.randomUUID().toString(), """
                        {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                         "annualRatePercent":5.12345,"termMonths":12,"firstDueDate":"2099-01-01"}"""
                        .formatted(ApiClient.BORROWER));

        assertThat(response.getStatusCode().value()).isEqualTo(400);
        assertThat(api.body(response).get("code").asText()).isEqualTo("validation");
        assertThat(jdbc.sql("SELECT count(*) FROM loans").query(Long.class).single()).isEqualTo(loansBefore);
        assertThat(jdbc.sql("SELECT count(*) FROM outbox").query(Long.class).single()).isEqualTo(outboxBefore);
    }

    @Test
    void aReplayedRequestWritesItsEventsOnce() {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        api.activate(loan);
        String key = UUID.randomUUID().toString();

        api.pay(loan, key, "100.00");
        api.pay(loan, key, "100.00");

        assertThat(outboxRows(ApiClient.idOf(loan), "loan.PaymentApplied.v1")).isEqualTo(1);
    }
}
