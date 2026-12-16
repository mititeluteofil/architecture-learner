package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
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

/** ADR-0019: a lost optimistic-locking race is answered 409, with its own problem type and code. */
@WebMvcTest(controllers = {LoansController.class, PaymentsController.class})
@Import(WebTestBeans.class)
class ConcurrentModificationTest {

    @Autowired
    MockMvc mvc;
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

    @Test
    void concurrentModificationIs409() throws Exception {
        LoanId loanId = LoanId.newId();
        when(activateLoan.handle(any())).thenThrow(new ConcurrentModification(loanId.value()));

        mvc.perform(post("/v1/loans/{id}/activation", loanId).contentType(MediaType.APPLICATION_JSON))
                .andExpect(status().isConflict())
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value("/problems/concurrent-modification"))
                .andExpect(jsonPath("$.code").value("concurrent-modification"))
                .andExpect(jsonPath("$.status").value(409))
                .andExpect(jsonPath("$.title").isNotEmpty());
    }

    @Test
    void aConflictIsNotStoredSoTheSameKeyCanRetry() throws Exception {
        LoanId loanId = LoanId.newId();
        String key = UUID.randomUUID().toString();
        when(activateLoan.handle(any())).thenThrow(new ConcurrentModification(loanId.value()));

        for (int i = 0; i < 2; i++) {
            mvc.perform(post("/v1/loans/{id}/activation", loanId).header("Idempotency-Key", key))
                    .andExpect(status().isConflict());
        }
    }
}
