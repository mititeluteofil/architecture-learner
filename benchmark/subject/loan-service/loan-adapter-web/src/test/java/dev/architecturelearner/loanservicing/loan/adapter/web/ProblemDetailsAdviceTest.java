package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;
import org.springframework.test.web.servlet.ResultActions;

import java.util.UUID;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** One test per row of the ADR-0014 mapping table, plus the inputs that never reach the domain. */
@WebMvcTest({LoansController.class, PaymentsController.class, DelinquencyRunsController.class})
@Import(WebTestSupport.class)
class ProblemDetailsAdviceTest {

    private static final String LOAN = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
    /** A money value reaches the domain through the originate request, the only route that still takes one. */
    private static final String ORIGINATE = """
            {"borrowerId":"0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b","principal":{"amount":"10.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"2030-02-01"}""";

    /** Fresh per test: the context, and so the idempotency store, is shared between tests. */
    private final String key = java.util.UUID.randomUUID().toString();

    @Autowired MockMvc mvc;
    @MockBean OriginateLoan originateLoan;
    @MockBean GetLoan getLoan;
    @MockBean ActivateLoan activateLoan;
    @MockBean CloseLoan closeLoan;
    @MockBean EvaluateDelinquency evaluateDelinquency;

    private static void problem(ResultActions result, int status, String type, String code) throws Exception {
        result.andExpect(status().is(status))
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value(type))
                .andExpect(jsonPath("$.status").value(status))
                .andExpect(jsonPath("$.code").value(code));
    }

    private ResultActions originate(String body) throws Exception {
        return mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(body));
    }

    @Test
    void loanNotFoundIs404() throws Exception {
        when(getLoan.execute(any())).thenThrow(new LoanNotFound("nope"));
        problem(mvc.perform(get("/v1/loans/{id}", LOAN)), 404, "/problems/loan-not-found", "loan-not-found");
    }

    @Test
    void illegalTransitionIs409() throws Exception {
        when(activateLoan.execute(any())).thenThrow(new IllegalTransition("ACTIVE", "ACTIVE"));
        problem(mvc.perform(post("/v1/loans/{id}/activation", LOAN)), 409, "/problems/illegal-transition",
                "illegal-transition");
    }

    @Test
    void currencyMismatchIs422() throws Exception {
        when(activateLoan.execute(any())).thenThrow(new CurrencyMismatch("USD vs EUR"));
        problem(mvc.perform(post("/v1/loans/{id}/activation", LOAN)), 422, "/problems/unprocessable-amount",
                "currency-mismatch");
    }

    @Test
    void invalidAmountIs422() throws Exception {
        when(activateLoan.execute(any())).thenThrow(new InvalidAmount("Payment must be positive"));
        problem(mvc.perform(post("/v1/loans/{id}/activation", LOAN)), 422, "/problems/unprocessable-amount",
                "invalid-amount");
    }

    @Test
    void theRemovedPaymentRouteIs410WithAPointerToPaymentsService() throws Exception {
        problem(mvc.perform(post("/v1/loans/{id}/payments", LOAN)), 410, "/problems/payments-moved",
                "payments-moved");
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content("{\"anything\":true}"))
                .andExpect(status().isGone())
                .andExpect(jsonPath("$.replacement").value("POST /v1/payments"));
    }

    @Test
    void negativeAmountIsRejectedByTheDomainValueObjectWith422() throws Exception {
        problem(originate(ORIGINATE.replace("10.00", "-5.00")), 422, "/problems/unprocessable-amount",
                "invalid-amount");
    }

    @Test
    void overPreciseAmountIs422() throws Exception {
        problem(originate(ORIGINATE.replace("10.00", "10.001")), 422, "/problems/unprocessable-amount",
                "invalid-amount");
    }

    @Test
    void aFailedRequestIsNotStoredSoTheKeyCanBeRetried() throws Exception {
        when(closeLoan.execute(any())).thenThrow(new IllegalTransition("DRAFT", "CLOSED"));
        // a failure is not stored: the retry runs the use case again instead of replaying
        problem(mvc.perform(post("/v1/loans/{id}/closure", LOAN).header("Idempotency-Key", key)), 409,
                "/problems/illegal-transition", "illegal-transition");
        problem(mvc.perform(post("/v1/loans/{id}/closure", LOAN).header("Idempotency-Key", key)), 409,
                "/problems/illegal-transition", "illegal-transition");
    }

    @Test
    void numericAmountIs400() throws Exception {
        problem(originate(ORIGINATE.replace("\"10.00\"", "10.00")), 400, "/problems/validation",
                "validation");
    }

    @Test
    void exponentAmountIs400() throws Exception {
        problem(originate(ORIGINATE.replace("10.00", "1E+999999999")), 400, "/problems/validation", "validation");
    }

    @Test
    void nonV7LoanIdIs400() throws Exception {
        problem(mvc.perform(get("/v1/loans/{id}", UUID.randomUUID())), 400, "/problems/validation", "validation");
    }

    @Test
    void malformedLoanIdIs400() throws Exception {
        problem(mvc.perform(get("/v1/loans/{id}", "not-a-uuid")), 400, "/problems/validation", "validation");
    }

    @Test
    void unknownCurrencyIs400() throws Exception {
        problem(originate(ORIGINATE.replace("EUR", "ZZZ")), 400, "/problems/validation", "validation");
    }

    @Test
    void lowercaseCurrencyIs400() throws Exception {
        problem(originate(ORIGINATE.replace("EUR", "eur")), 400, "/problems/validation", "validation");
    }

    @Test
    void malformedJsonIs400() throws Exception {
        problem(originate("{"), 400, "/problems/validation", "validation");
    }

    @Test
    void blankIdempotencyKeyIs400() throws Exception {
        problem(mvc.perform(post("/v1/loans/{id}/activation", LOAN).header("Idempotency-Key", "")), 400,
                "/problems/validation", "validation");
    }

    @Test
    void unexpectedFailureIs500WithoutLeakingTheMessage() throws Exception {
        when(getLoan.execute(any())).thenThrow(new IllegalStateException("secret internals"));
        problem(mvc.perform(get("/v1/loans/{id}", LOAN)), 500, "/problems/internal-error", "internal-error");
        mvc.perform(get("/v1/loans/{id}", LOAN)).andExpect(jsonPath("$.detail").value("An unexpected error occurred"));
    }
}
