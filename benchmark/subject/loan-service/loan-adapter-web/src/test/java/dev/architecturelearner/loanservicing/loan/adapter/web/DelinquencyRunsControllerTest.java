package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import static org.mockito.Mockito.verify;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(controllers = DelinquencyRunsController.class)
@Import(WebTestBeans.class)
class DelinquencyRunsControllerTest {

    @Autowired
    MockMvc mvc;
    @MockBean
    EvaluateDelinquency evaluateDelinquency;

    @Test
    void runReturns202WithNoBodyAndPassesTheLoanId() throws Exception {
        Loan loan = TestLoans.active();

        mvc.perform(post("/v1/delinquency-runs").contentType(MediaType.APPLICATION_JSON)
                        .content("{\"loanId\":\"" + loan.id() + "\"}"))
                .andExpect(status().isAccepted())
                .andExpect(content().string(""));

        verify(evaluateDelinquency).handle(new EvaluateDelinquency.Command(loan.id()));
    }

    @Test
    void aReplayWithTheSameKeyDoesNotRunAgain() throws Exception {
        Loan loan = TestLoans.active();
        String body = "{\"loanId\":\"" + loan.id() + "\"}";

        for (int i = 0; i < 2; i++) {
            mvc.perform(post("/v1/delinquency-runs").header("Idempotency-Key", "run-1")
                            .contentType(MediaType.APPLICATION_JSON).content(body))
                    .andExpect(status().isAccepted());
        }

        verify(evaluateDelinquency).handle(new EvaluateDelinquency.Command(loan.id()));
    }
}
