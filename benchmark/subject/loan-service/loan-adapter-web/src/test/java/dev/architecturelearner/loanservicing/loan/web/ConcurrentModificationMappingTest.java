package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.error.ConcurrentModification;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.test.web.servlet.MockMvc;

import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.draftLoan;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.doThrow;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** The optimistic-lock failure maps to 409 (ADR-0014, ADR-0019). */
@WebMvcTest(LoansController.class)
@Import(WebTestSupport.class)
class ConcurrentModificationMappingTest {

    @Autowired
    MockMvc mvc;
    @MockBean
    OriginateLoan originate;
    @MockBean
    GetLoan getLoan;
    @MockBean
    ActivateLoan activate;
    @MockBean
    ApplyPayment applyPayment;
    @MockBean
    CloseLoan close;

    @Test
    void concurrentModificationIs409() throws Exception {
        var loan = draftLoan();
        doThrow(new ConcurrentModification(loan.id().toString(), 3)).when(activate).activate(any());

        mvc.perform(post("/v1/loans/" + loan.id() + "/activation"))
            .andExpect(status().isConflict())
            .andExpect(content().contentTypeCompatibleWith("application/problem+json"))
            .andExpect(jsonPath("$.type").value("/problems/concurrent-modification"))
            .andExpect(jsonPath("$.code").value("concurrent-modification"));
    }
}
