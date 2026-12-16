package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;
import org.springframework.test.web.servlet.MvcResult;
import org.springframework.test.web.servlet.ResultActions;

import java.time.Duration;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(controllers = {LoansController.class, PaymentsController.class})
@Import(WebTestBeans.class)
class IdempotencyTest {

    private static final String PAYMENT = """
            {"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}""";

    @Autowired
    MockMvc mvc;
    @Autowired
    MutableClock clock;
    @MockBean
    OriginateLoan originateLoan;
    @MockBean
    GetLoan getLoan;
    @MockBean
    ActivateLoan activateLoan;
    @MockBean
    CloseLoan closeLoan;
    @MockBean
    ApplyPayment applyPayment;

    private final LoanId loanId = LoanId.newId();
    /** The store lives in the cached Spring context, so each test needs its own key. */
    private final String key = UUID.randomUUID().toString();

    private static PaymentApplication anApplication() {
        Money zero = Money.zero(TestLoans.EUR);
        return new PaymentApplication(new PaymentId(UUID.randomUUID()), zero, zero, List.of());
    }

    private ResultActions pay(UUID id, String key, String body) throws Exception {
        return mvc.perform(post("/v1/loans/{id}/payments", id).header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(body));
    }

    private ResultActions originate(String key) throws Exception {
        return mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(TestLoans.originateBody()));
    }

    @Test
    void replayReturnsTheStoredResponseAndAppliesThePaymentOnce() throws Exception {
        when(applyPayment.handle(any())).thenAnswer(inv -> anApplication());

        String first = pay(loanId.value(), key, PAYMENT).andExpect(status().isOk()).andReturn()
                .getResponse().getContentAsString();
        String second = pay(loanId.value(), key, PAYMENT).andExpect(status().isOk()).andReturn()
                .getResponse().getContentAsString();

        assertThat(second).isEqualTo(first);
        verify(applyPayment, times(1)).handle(any());
    }

    @Test
    void replayOfOriginationKeepsTheLocation() throws Exception {
        Loan loan = TestLoans.draft();
        when(originateLoan.handle(any())).thenReturn(loan);

        originate(key).andExpect(status().isCreated());
        originate(key).andExpect(status().isCreated())
                .andExpect(header().string("Location", "http://localhost/v1/loans/" + loan.id()))
                .andExpect(jsonPath("$.id").value(loan.id().toString()));

        verify(originateLoan, times(1)).handle(any());
    }

    @Test
    void sameKeyWithADifferentBodyIsAConflict() throws Exception {
        when(applyPayment.handle(any())).thenAnswer(inv -> anApplication());
        pay(loanId.value(), key, PAYMENT).andExpect(status().isOk());

        pay(loanId.value(), key, PAYMENT.replace("100.00", "101.00")).andExpect(status().isUnprocessableEntity())
                .andExpect(jsonPath("$.code").value("idempotency-conflict"));
        verify(applyPayment, times(1)).handle(any());
    }

    @Test
    void sameKeyOnAnotherPathIsAConflict() throws Exception {
        when(applyPayment.handle(any())).thenAnswer(inv -> anApplication());
        pay(loanId.value(), key, PAYMENT).andExpect(status().isOk());

        pay(LoanId.newId().value(), key, PAYMENT).andExpect(status().isUnprocessableEntity())
                .andExpect(jsonPath("$.code").value("idempotency-conflict"));
        verify(applyPayment, times(1)).handle(any());
    }

    @Test
    void aFailedRequestIsNotStoredSoTheKeyCanBeRetried() throws Exception {
        when(applyPayment.handle(any())).thenThrow(new LoanNotFound(loanId.value()))
                .thenAnswer(inv -> anApplication());

        pay(loanId.value(), key, PAYMENT).andExpect(status().isNotFound());
        pay(loanId.value(), key, PAYMENT).andExpect(status().isOk());
    }

    @Test
    void aKeyExpiresAfter24Hours() throws Exception {
        when(applyPayment.handle(any())).thenAnswer(inv -> anApplication());
        pay(loanId.value(), key, PAYMENT).andExpect(status().isOk());

        clock.advance(Duration.ofHours(24).minusSeconds(1));
        pay(loanId.value(), key, PAYMENT).andExpect(status().isOk());
        verify(applyPayment, times(1)).handle(any());

        clock.advance(Duration.ofSeconds(1));
        // Expired: the key is free again, even for a different body.
        pay(loanId.value(), key, PAYMENT.replace("100.00", "101.00")).andExpect(status().isOk());
        verify(applyPayment, times(2)).handle(any());
    }

    @Test
    void concurrentRequestsWithOneKeyRunTheUseCaseOnce() throws Exception {
        int threads = 8;
        when(applyPayment.handle(any())).thenAnswer(inv -> {
            Thread.sleep(50);
            return anApplication();
        });
        CountDownLatch start = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(threads);
        try {
            List<Future<MvcResult>> results = new ArrayList<>();
            for (int i = 0; i < threads; i++) {
                results.add(pool.submit(() -> {
                    start.await();
                    return pay(loanId.value(), key, PAYMENT).andReturn();
                }));
            }
            start.countDown();
            String firstBody = null;
            for (Future<MvcResult> result : results) {
                var response = result.get().getResponse();
                assertThat(response.getStatus()).isEqualTo(200);
                firstBody = firstBody == null ? response.getContentAsString() : firstBody;
                assertThat(response.getContentAsString()).isEqualTo(firstBody);
            }
        } finally {
            pool.shutdownNow();
        }
        verify(applyPayment, times(1)).handle(any());
    }
}
