package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Primary;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpStatus;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.Optional;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.atomic.AtomicReference;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/**
 * ADR-0019 against the real database: a lost race is a {@link ConcurrentModification} and changes nothing, and
 * retried parallel payments lose nothing. Since P6 payments no longer come in over HTTP, they are applied through the
 * {@link ApplyPayment} use case, which is what the command handler runs. The 409 Problem Details mapping itself is
 * covered by {@code ConcurrentModificationAdviceTest}; the old HTTP route is now a 410.
 */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class ConcurrentModificationHttpTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Currency USD = Currency.getInstance("USD");

    /**
     * A foreign-currency payment asks for a rate after the loan is loaded and before it is saved. The hook runs
     * another payment in that gap, which makes the outer save deterministically stale.
     */
    @TestConfiguration
    static class RaceConfiguration {
        static final AtomicReference<Runnable> BETWEEN_LOAD_AND_SAVE = new AtomicReference<>();

        @Bean
        @Primary
        ExchangeRates racingRates() {
            return (from, to) -> {
                Runnable hook = BETWEEN_LOAD_AND_SAVE.getAndSet(null);
                if (hook != null) {
                    hook.run();
                }
                return Optional.of(BigDecimal.ONE);
            };
        }
    }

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

    private void pay(String location, String amount, Currency currency) {
        LoanId id = new LoanId(UUID.fromString(location.substring(location.lastIndexOf('/') + 1)));
        applyPayment.execute(new ApplyPayment.Command(id, PaymentId.newId(), new Money(new BigDecimal(amount), currency)));
    }

    /** An ACTIVE EUR loan of 1000.00 over three months; returns its URL path. */
    private String activeLoan() throws Exception {
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        String location = post("/v1/loans", UUID.randomUUID().toString(), originate)
                .getHeaders().getLocation().toString();
        assertThat(post(location + "/activation", null, null).getStatusCode()).isEqualTo(HttpStatus.OK);
        return location;
    }

    private BigDecimal totalPaid(String location) throws Exception {
        BigDecimal total = BigDecimal.ZERO;
        for (JsonNode installment : json(rest.getForEntity(location + "/schedule", String.class)).get("installments")) {
            total = total.add(new BigDecimal(installment.get("principalPaid").get("amount").asText()))
                    .add(new BigDecimal(installment.get("interestPaid").get("amount").asText()));
        }
        return total;
    }

    @Test
    void theOldPaymentRouteIs410AndChangesNothing() throws Exception {
        String location = activeLoan();
        ResponseEntity<String> gone = post(location + "/payments", "gone-" + UUID.randomUUID(),
                "{\"amount\":{\"amount\":\"100.00\",\"currency\":\"EUR\"}}");

        assertThat(gone.getStatusCode()).isEqualTo(HttpStatus.GONE);
        assertThat(json(gone).get("type").asText()).isEqualTo("/problems/payments-moved");
        assertThat(totalPaid(location)).isEqualByComparingTo("0");
    }

    @Test
    void aLostRaceIsAConcurrentModificationAndChangesNothing() throws Exception {
        String location = activeLoan();
        // Another thread, so the winner has its own transaction like a concurrent request would.
        RaceConfiguration.BETWEEN_LOAD_AND_SAVE.set(
                () -> CompletableFuture.runAsync(() -> pay(location, "100.00", EUR)).join());

        assertThatThrownBy(() -> pay(location, "10.00", USD)).isInstanceOf(ConcurrentModification.class);

        // Only the winner's 100.00 is stored.
        assertThat(totalPaid(location)).isEqualByComparingTo("100.00");
    }

    @Test
    void parallelPaymentsRetriedOnConflictLeaveTheRightBalance() throws Exception {
        String location = activeLoan();
        int payers = 6;
        ExecutorService pool = Executors.newFixedThreadPool(payers);
        try {
            List<Future<Integer>> conflicts = new ArrayList<>();
            for (int i = 0; i < payers; i++) {
                conflicts.add(pool.submit(() -> {
                    int lost = 0;
                    for (int attempt = 0; attempt < 100; attempt++) {
                        try {
                            pay(location, "20.00", EUR);
                            return lost;
                        } catch (ConcurrentModification e) {
                            lost++;
                        }
                    }
                    throw new AssertionError("payment never went through");
                }));
            }
            for (Future<Integer> result : conflicts) {
                result.get();
            }
        } finally {
            pool.shutdownNow();
        }

        assertThat(totalPaid(location)).isEqualByComparingTo("120.00");
        JsonNode loan = json(rest.getForEntity(location, String.class));
        BigDecimal principalPaid = new BigDecimal("1000.00")
                .subtract(new BigDecimal(loan.get("outstanding").get("amount").asText()));
        assertThat(principalPaid.signum()).isPositive();
        assertThat(principalPaid).isLessThan(new BigDecimal("120.00"));
    }
}
