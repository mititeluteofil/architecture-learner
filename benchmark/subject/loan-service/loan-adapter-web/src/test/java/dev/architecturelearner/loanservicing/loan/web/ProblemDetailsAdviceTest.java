package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import java.util.UUID;

import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.draftLoan;
import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.originateJson;
import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.paymentJson;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.doThrow;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** One test per row of the error mapping table (ADR-0014). */
@WebMvcTest(LoansController.class)
@Import(WebTestSupport.class)
class ProblemDetailsAdviceTest {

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
    void beanValidationFailureIs400Validation() throws Exception {
        mvc.perform(post("/v1/loans").header("Idempotency-Key", "k")
                .contentType(MediaType.APPLICATION_JSON).content(originateJson("not-a-number")))
            .andExpect(status().isBadRequest())
            .andExpect(content().contentTypeCompatibleWith("application/problem+json"))
            .andExpect(jsonPath("$.type").value("/problems/validation"))
            .andExpect(jsonPath("$.code").value("validation"));
    }

    @Test
    void malformedUuidIs400Validation() throws Exception {
        mvc.perform(get("/v1/loans/not-a-uuid"))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void nonV7UuidIs400Validation() throws Exception {
        mvc.perform(get("/v1/loans/" + UUID.randomUUID()))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void missingIdempotencyKeyIs400Validation() throws Exception {
        mvc.perform(post("/v1/loans").contentType(MediaType.APPLICATION_JSON).content(originateJson("100.00")))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void termOutOfRangeIs400Validation() throws Exception {
        mvc.perform(post("/v1/loans").header("Idempotency-Key", "k")
                .contentType(MediaType.APPLICATION_JSON)
                .content(originateJson("100.00").replace("\"termMonths\":3", "\"termMonths\":0")))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void loanNotFoundIs404() throws Exception {
        when(getLoan.get(any())).thenThrow(new LoanNotFound("x"));

        mvc.perform(get("/v1/loans/" + draftLoan().id()))
            .andExpect(status().isNotFound())
            .andExpect(content().contentTypeCompatibleWith("application/problem+json"))
            .andExpect(jsonPath("$.type").value("/problems/loan-not-found"))
            .andExpect(jsonPath("$.code").value("loan-not-found"));
    }

    @Test
    void illegalTransitionIs409() throws Exception {
        doThrow(new IllegalTransition("Active", "Active")).when(activate).activate(any());

        mvc.perform(post("/v1/loans/" + draftLoan().id() + "/activation"))
            .andExpect(status().isConflict())
            .andExpect(jsonPath("$.type").value("/problems/illegal-transition"))
            .andExpect(jsonPath("$.code").value("illegal-transition"));
    }

    @Test
    void currencyMismatchIs422() throws Exception {
        when(applyPayment.apply(any())).thenThrow(new CurrencyMismatch("EUR", "USD"));

        mvc.perform(post("/v1/loans/" + draftLoan().id() + "/payments").header("Idempotency-Key", "k")
                .contentType(MediaType.APPLICATION_JSON).content(paymentJson("10.00")))
            .andExpect(status().isUnprocessableEntity())
            .andExpect(jsonPath("$.type").value("/problems/unprocessable-amount"))
            .andExpect(jsonPath("$.code").value("currency-mismatch"));
    }

    @Test
    void invalidAmountIs422() throws Exception {
        when(applyPayment.apply(any())).thenThrow(new InvalidAmount("too many decimals"));

        mvc.perform(post("/v1/loans/" + draftLoan().id() + "/payments").header("Idempotency-Key", "k")
                .contentType(MediaType.APPLICATION_JSON).content(paymentJson("10.00")))
            .andExpect(status().isUnprocessableEntity())
            .andExpect(jsonPath("$.type").value("/problems/unprocessable-amount"))
            .andExpect(jsonPath("$.code").value("invalid-amount"));
    }

    @Test
    void idempotencyKeyReusedWithDifferentBodyIs422() throws Exception {
        Loan loan = draftLoan();
        when(originate.originate(any())).thenReturn(loan.id());
        when(getLoan.get(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans").header("Idempotency-Key", "same")
                .contentType(MediaType.APPLICATION_JSON).content(originateJson("100.00")))
            .andExpect(status().isCreated());

        mvc.perform(post("/v1/loans").header("Idempotency-Key", "same")
                .contentType(MediaType.APPLICATION_JSON).content(originateJson("200.00")))
            .andExpect(status().isUnprocessableEntity())
            .andExpect(jsonPath("$.type").value("/problems/idempotency-conflict"))
            .andExpect(jsonPath("$.code").value("idempotency-conflict"));
    }
}
