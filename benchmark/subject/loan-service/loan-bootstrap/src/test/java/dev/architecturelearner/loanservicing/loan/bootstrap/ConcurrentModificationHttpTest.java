package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.BeansException;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.beans.factory.config.BeanPostProcessor;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;
import org.springframework.http.ResponseEntity;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.util.Optional;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.CyclicBarrier;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * ADR-0019 over HTTP, against the real database: two payments to one loan both load version 1 and both try to save.
 * The barrier makes the race certain instead of likely.
 */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
@Import(ConcurrentModificationHttpTest.RaceConfiguration.class)
class ConcurrentModificationHttpTest {

    /** While set, {@code findById} waits here after loading, so concurrent requests hold the same version. */
    static final AtomicReference<CyclicBarrier> BARRIER = new AtomicReference<>();

    @TestConfiguration
    static class RaceConfiguration {
        @Bean
        static BeanPostProcessor racingRepository() {
            return new BeanPostProcessor() {
                @Override
                public Object postProcessAfterInitialization(Object bean, String name) throws BeansException {
                    if (!(bean instanceof LoanRepository delegate)) {
                        return bean;
                    }
                    return new LoanRepository() {
                        @Override
                        public Optional<Loan> findById(LoanId id) {
                            Optional<Loan> loan = delegate.findById(id);
                            CyclicBarrier barrier = BARRIER.get();
                            if (barrier != null) {
                                try {
                                    barrier.await(20, TimeUnit.SECONDS);
                                } catch (Exception e) {
                                    throw new IllegalStateException(e);
                                }
                            }
                            return loan;
                        }

                        @Override
                        public void save(Loan loan) {
                            delegate.save(loan);
                        }
                    };
                }
            };
        }
    }

    @Autowired
    TestRestTemplate rest;
    @Autowired
    JdbcClient jdbc;

    @AfterEach
    void disarm() {
        BARRIER.set(null);
    }

    @Test
    void ofTwoConcurrentPaymentsOneIs200AndTheOtherIs409ConcurrentModification() throws Exception {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        assertThat(api.activate(loan).getStatusCode().value()).isEqualTo(200);

        BARRIER.set(new CyclicBarrier(2));
        String loserKey = UUID.randomUUID().toString();
        var first = CompletableFuture.supplyAsync(() -> api.pay(loan, UUID.randomUUID().toString(), "50.00"));
        var second = CompletableFuture.supplyAsync(() -> api.pay(loan, loserKey, "50.00"));
        ResponseEntity<String> a = first.get(60, TimeUnit.SECONDS);
        ResponseEntity<String> b = second.get(60, TimeUnit.SECONDS);
        BARRIER.set(null);

        assertThat(java.util.List.of(a.getStatusCode().value(), b.getStatusCode().value()))
                .containsExactlyInAnyOrder(200, 409);
        ResponseEntity<String> conflict = a.getStatusCode().value() == 409 ? a : b;
        assertThat(api.body(conflict).get("code").asText()).isEqualTo("concurrent-modification");
        assertThat(api.body(conflict).get("type").asText()).isEqualTo("/problems/concurrent-modification");

        // Only the winner's payment exists: 50.00 paid, one PaymentApplied event.
        assertThat(api.body(api.get(loan)).get("outstanding").get("amount").asText()).isEqualTo("1156.00");
        assertThat(jdbc.sql("SELECT count(*) FROM outbox WHERE aggregate_id = :id AND event_type = 'loan.PaymentApplied.v1'")
                .param("id", ApiClient.idOf(loan)).query(Long.class).single()).isEqualTo(1);
    }

    @Test
    void theLosingRequestCanBeRetriedWithTheSameKey() throws Exception {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        api.activate(loan);

        BARRIER.set(new CyclicBarrier(2));
        String keyA = UUID.randomUUID().toString();
        String keyB = UUID.randomUUID().toString();
        var first = CompletableFuture.supplyAsync(() -> api.pay(loan, keyA, "10.00"));
        var second = CompletableFuture.supplyAsync(() -> api.pay(loan, keyB, "20.00"));
        ResponseEntity<String> a = first.get(60, TimeUnit.SECONDS);
        ResponseEntity<String> b = second.get(60, TimeUnit.SECONDS);
        BARRIER.set(null);

        String loserKey = a.getStatusCode().value() == 409 ? keyA : keyB;
        String loserAmount = a.getStatusCode().value() == 409 ? "10.00" : "20.00";
        ResponseEntity<String> retry = api.pay(loan, loserKey, loserAmount);

        assertThat(retry.getStatusCode().value()).isEqualTo(200);
    }
}
