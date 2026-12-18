package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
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
import static org.mockito.Mockito.doThrow;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(DelinquencyRunsController.class)
@Import(WebTestSupport.class)
class DelinquencyRunsControllerTest {

    @Autowired
    MockMvc mvc;
    @MockBean
    EvaluateDelinquency evaluate;

    @Test
    void runEvaluatesEveryLoanAndReturns202() throws Exception {
        LoanId a = LoanId.newId();
        LoanId b = LoanId.newId();

        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                .content("{\"loanIds\":[\"%s\",\"%s\"]}".formatted(a, b)))
            .andExpect(status().isAccepted())
            .andExpect(jsonPath("$.evaluated").value(2));

        verify(evaluate).evaluate(new EvaluateDelinquency.Command(a));
        verify(evaluate).evaluate(new EvaluateDelinquency.Command(b));
    }

    @Test
    void replayWithSameKeyDoesNotEvaluateAgain() throws Exception {
        String body = "{\"loanIds\":[\"%s\"]}".formatted(LoanId.newId());

        for (int i = 0; i < 2; i++) {
            mvc.perform(post("/v1/delinquency-runs").header("Idempotency-Key", "run-1")
                    .contentType(MediaType.APPLICATION_JSON).content(body))
                .andExpect(status().isAccepted());
        }

        verify(evaluate, times(1)).evaluate(any());
    }

    @Test
    void emptyLoanListIsRejected() throws Exception {
        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                .content("{\"loanIds\":[]}"))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void nonV7LoanIdIsRejected() throws Exception {
        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                .content("{\"loanIds\":[\"%s\"]}".formatted(UUID.randomUUID())))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void unknownLoanIs404() throws Exception {
        doThrow(new LoanNotFound("x")).when(evaluate).evaluate(any());

        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                .content("{\"loanIds\":[\"%s\"]}".formatted(LoanId.newId())))
            .andExpect(status().isNotFound())
            .andExpect(jsonPath("$.type").value("/problems/loan-not-found"));
    }
}
