package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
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
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(controllers = LoansController.class)
@Import(WebTestBeans.class)
class IdempotencyTest {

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

    private final LoanId loanId = LoanId.newId();
    /** The store lives in the cached Spring context, so each test needs its own key. */
    private final String key = UUID.randomUUID().toString();

    private static final String ORIGINATE = TestLoans.originateBody();
    private static final String OTHER_ORIGINATE = ORIGINATE.replace("1200.00", "1300.00");

    private ResultActions originate(String key, String body) throws Exception {
        return mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(body));
    }

    private ResultActions originate(String key) throws Exception {
        return originate(key, ORIGINATE);
    }

    @Test
    void replayReturnsTheStoredResponseAndRunsTheUseCaseOnce() throws Exception {
        when(originateLoan.handle(any())).thenAnswer(inv -> TestLoans.draft());

        String first = originate(key).andExpect(status().isCreated()).andReturn().getResponse().getContentAsString();
        String second = originate(key).andExpect(status().isCreated()).andReturn().getResponse().getContentAsString();

        assertThat(second).isEqualTo(first);
        verify(originateLoan, times(1)).handle(any());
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
        when(originateLoan.handle(any())).thenAnswer(inv -> TestLoans.draft());
        originate(key).andExpect(status().isCreated());

        originate(key, OTHER_ORIGINATE).andExpect(status().isUnprocessableEntity())
                .andExpect(jsonPath("$.code").value("idempotency-conflict"));
        verify(originateLoan, times(1)).handle(any());
    }

    @Test
    void sameKeyOnAnotherPathIsAConflict() throws Exception {
        when(originateLoan.handle(any())).thenAnswer(inv -> TestLoans.draft());
        originate(key).andExpect(status().isCreated());

        mvc.perform(post("/v1/loans/{id}/activation", loanId.value()).header("Idempotency-Key", key))
                .andExpect(status().isUnprocessableEntity())
                .andExpect(jsonPath("$.code").value("idempotency-conflict"));
        verify(originateLoan, times(1)).handle(any());
        verifyNoInteractions(activateLoan);
    }

    @Test
    void aFailedRequestIsNotStoredSoTheKeyCanBeRetried() throws Exception {
        when(originateLoan.handle(any())).thenThrow(new InvalidAmount("too small"))
                .thenAnswer(inv -> TestLoans.draft());

        originate(key).andExpect(status().isUnprocessableEntity());
        originate(key).andExpect(status().isCreated());
    }

    @Test
    void aKeyExpiresAfter24Hours() throws Exception {
        when(originateLoan.handle(any())).thenAnswer(inv -> TestLoans.draft());
        originate(key).andExpect(status().isCreated());

        clock.advance(Duration.ofHours(24).minusSeconds(1));
        originate(key).andExpect(status().isCreated());
        verify(originateLoan, times(1)).handle(any());

        clock.advance(Duration.ofSeconds(1));
        // Expired: the key is free again, even for a different body.
        originate(key, OTHER_ORIGINATE).andExpect(status().isCreated());
        verify(originateLoan, times(2)).handle(any());
    }

    @Test
    void concurrentRequestsWithOneKeyRunTheUseCaseOnce() throws Exception {
        int threads = 8;
        when(originateLoan.handle(any())).thenAnswer(inv -> {
            Thread.sleep(50);
            return TestLoans.draft();
        });
        CountDownLatch start = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(threads);
        try {
            List<Future<MvcResult>> results = new ArrayList<>();
            for (int i = 0; i < threads; i++) {
                results.add(pool.submit(() -> {
                    start.await();
                    return originate(key).andReturn();
                }));
            }
            start.countDown();
            String firstBody = null;
            for (Future<MvcResult> result : results) {
                var response = result.get().getResponse();
                assertThat(response.getStatus()).isEqualTo(201);
                firstBody = firstBody == null ? response.getContentAsString() : firstBody;
                assertThat(response.getContentAsString()).isEqualTo(firstBody);
            }
        } finally {
            pool.shutdownNow();
        }
        verify(originateLoan, times(1)).handle(any());
    }
}
