package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import java.util.UUID;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** ADR-0019: a lost optimistic-lock race is HTTP 409 Problem Details, distinct from an illegal transition. */
@WebMvcTest({LoansController.class, PaymentsController.class, DelinquencyRunsController.class})
@Import(WebTestSupport.class)
class ConcurrentModificationAdviceTest {

    private static final String LOAN = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

    @Autowired MockMvc mvc;
    @MockBean OriginateLoan originateLoan;
    @MockBean GetLoan getLoan;
    @MockBean ActivateLoan activateLoan;
    @MockBean CloseLoan closeLoan;
    @MockBean ApplyPayment applyPayment;
    @MockBean EvaluateDelinquency evaluateDelinquency;

    @Test
    void aPaymentThatLosesTheRaceIs409() throws Exception {
        when(applyPayment.execute(any())).thenThrow(new ConcurrentModification(new LoanId(UUID.fromString(LOAN))));
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", UUID.randomUUID().toString())
                        .contentType(MediaType.APPLICATION_JSON)
                        .content("{\"amount\":{\"amount\":\"10.00\",\"currency\":\"EUR\"}}"))
                .andExpect(status().isConflict())
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value("/problems/concurrent-modification"))
                .andExpect(jsonPath("$.status").value(409))
                .andExpect(jsonPath("$.code").value("concurrent-modification"));
    }

    @Test
    void aDelinquencyRunThatLosesTheRaceIs409() throws Exception {
        when(evaluateDelinquency.execute(any())).thenThrow(new ConcurrentModification(new LoanId(UUID.fromString(LOAN))));
        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                        .content("{\"loanId\":\"" + LOAN + "\"}"))
                .andExpect(status().isConflict())
                .andExpect(jsonPath("$.code").value("concurrent-modification"));
    }
}
