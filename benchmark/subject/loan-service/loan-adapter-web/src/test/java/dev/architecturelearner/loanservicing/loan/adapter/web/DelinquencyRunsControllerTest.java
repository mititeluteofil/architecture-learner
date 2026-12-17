package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(DelinquencyRunsController.class)
@Import(WebTestSupport.class)
class DelinquencyRunsControllerTest {

    /** Fresh per test: the context, and so the idempotency store, is shared between tests. */
    private final String key = java.util.UUID.randomUUID().toString();

    @Autowired MockMvc mvc;
    @MockBean EvaluateDelinquency evaluateDelinquency;

    @Test
    void runReturns202AndSendsTheLoanId() throws Exception {
        Loan loan = WebTestSupport.draftLoan();
        when(evaluateDelinquency.execute(any())).thenReturn(loan);

        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                        .content("{\"loanId\":\"" + loan.id() + "\"}"))
                .andExpect(status().isAccepted())
                .andExpect(jsonPath("$.id").value(loan.id().toString()));

        ArgumentCaptor<EvaluateDelinquency.Command> captor = ArgumentCaptor.forClass(EvaluateDelinquency.Command.class);
        verify(evaluateDelinquency).execute(captor.capture());
        assertThat(captor.getValue().loanId()).isEqualTo(loan.id());
    }

    @Test
    void replayWithAKeyRunsOnce() throws Exception {
        Loan loan = WebTestSupport.draftLoan();
        when(evaluateDelinquency.execute(any())).thenReturn(loan);
        for (int i = 0; i < 2; i++) {
            mvc.perform(post("/v1/delinquency-runs").header("Idempotency-Key", key)
                            .contentType(MediaType.APPLICATION_JSON).content("{\"loanId\":\"" + loan.id() + "\"}"))
                    .andExpect(status().isAccepted());
        }
        verify(evaluateDelinquency, times(1)).execute(any());
    }

    @Test
    void missingLoanIdIs400() throws Exception {
        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON).content("{}"))
                .andExpect(status().isBadRequest())
                .andExpect(jsonPath("$.type").value("/problems/validation"));
    }
}
