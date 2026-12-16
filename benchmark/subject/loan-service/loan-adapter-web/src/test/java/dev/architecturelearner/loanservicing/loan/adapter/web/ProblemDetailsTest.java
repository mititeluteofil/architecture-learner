package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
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
import org.springframework.test.web.servlet.ResultActions;

import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** One test per row of the error mapping table (ADR-0014), plus the input mistakes that map to 400. */
@WebMvcTest(controllers = {LoansController.class, PaymentsController.class})
@Import(WebTestBeans.class)
class ProblemDetailsTest {

    private static final String PAYMENT = """
            {"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}""";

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

    private final LoanId loanId = LoanId.newId();
    private final String key = UUID.randomUUID().toString();

    private ResultActions pay(String key, String body) throws Exception {
        var request = post("/v1/loans/{id}/payments", loanId).contentType(MediaType.APPLICATION_JSON).content(body);
        return mvc.perform(key == null ? request : request.header("Idempotency-Key", key));
    }

    private static void problem(ResultActions result, int status, String type, String code) throws Exception {
        result.andExpect(status().is(status))
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value("/problems/" + type))
                .andExpect(jsonPath("$.code").value(code))
                .andExpect(jsonPath("$.status").value(status))
                .andExpect(jsonPath("$.title").isNotEmpty());
    }

    @Test
    void beanValidationFailureIs400Validation() throws Exception {
        problem(mvc.perform(post("/v1/loans").header("Idempotency-Key", "k")
                .contentType(MediaType.APPLICATION_JSON).content("{}")), 400, "validation", "validation");
        verifyNoInteractions(originateLoan);
    }

    @Test
    void malformedAmountPatternIs400Validation() throws Exception {
        problem(pay("k", PAYMENT.replace("100.00", "abc")), 400, "validation", "validation");
        verifyNoInteractions(applyPayment);
    }

    @Test
    void missingIdempotencyKeyIs400Validation() throws Exception {
        problem(pay(null, PAYMENT), 400, "validation", "validation");
        verifyNoInteractions(applyPayment);
    }

    @Test
    void unreadableJsonIs400Validation() throws Exception {
        problem(pay("k", "{not json"), 400, "validation", "validation");
    }

    @Test
    void numericAmountIsRejectedNotCoercedToAString() throws Exception {
        problem(pay("k", PAYMENT.replace("\"100.00\"", "100.00")), 400, "validation", "validation");
        verifyNoInteractions(applyPayment);
    }

    @Test
    void badUuidInThePathIs400Validation() throws Exception {
        problem(mvc.perform(get("/v1/loans/not-a-uuid")), 400, "validation", "validation");
    }

    @Test
    void nonV7LoanIdIs400Validation() throws Exception {
        problem(mvc.perform(get("/v1/loans/{id}", UUID.randomUUID())), 400, "validation", "validation");
        verifyNoInteractions(getLoan);
    }

    @Test
    void unknownCurrencyIs400Validation() throws Exception {
        problem(pay("k", PAYMENT.replace("EUR", "ZZZ")), 400, "validation", "validation");
    }

    @Test
    void domainIllegalArgumentIs400Validation() throws Exception {
        when(applyPayment.handle(any())).thenThrow(new IllegalArgumentException("Payment dated before activation"));
        problem(pay("k", PAYMENT), 400, "validation", "validation");
    }

    @Test
    void loanNotFoundIs404() throws Exception {
        when(getLoan.handle(any())).thenThrow(new LoanNotFound(loanId.value()));
        problem(mvc.perform(get("/v1/loans/{id}", loanId)), 404, "loan-not-found", "loan-not-found");
    }

    @Test
    void illegalTransitionIs409() throws Exception {
        when(activateLoan.handle(any())).thenThrow(new IllegalTransition("Active", "Active"));
        problem(mvc.perform(post("/v1/loans/{id}/activation", loanId)), 409, "illegal-transition",
                "illegal-transition");
    }

    @Test
    void currencyMismatchIs422() throws Exception {
        when(applyPayment.handle(any())).thenThrow(
                new CurrencyMismatch(Currency.getInstance("EUR"), Currency.getInstance("USD")));
        problem(pay("k", PAYMENT), 422, "unprocessable-amount", "currency-mismatch");
    }

    @Test
    void invalidAmountIs422() throws Exception {
        when(applyPayment.handle(any())).thenThrow(new InvalidAmount("Payment must be positive"));
        problem(pay("k", PAYMENT), 422, "unprocessable-amount", "invalid-amount");
    }

    @Test
    void tooManyDecimalsPassTheContractAndAreAnswered422() throws Exception {
        problem(pay("k", PAYMENT.replace("100.00", "100.001")), 422, "unprocessable-amount", "invalid-amount");
        verifyNoInteractions(applyPayment);
    }

    @Test
    void keyReusedWithADifferentRequestIs422() throws Exception {
        Money zero = Money.zero(TestLoans.EUR);
        when(applyPayment.handle(any()))
                .thenReturn(new PaymentApplication(new PaymentId(UUID.randomUUID()), zero, zero, List.of()));
        pay(key, PAYMENT).andExpect(status().isOk());

        problem(pay(key, PAYMENT.replace("100.00", "200.00")), 422, "idempotency-conflict",
                "idempotency-conflict");
    }
}
