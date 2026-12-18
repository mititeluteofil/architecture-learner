package dev.architecturelearner.loanservicing.payments.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.error.DuplicateIdempotencyKey;
import dev.architecturelearner.loanservicing.payments.domain.error.IdempotencyConflict;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** One test per row of the error mapping table (ADR-0014), and the happy paths. */
@WebMvcTest(PaymentsController.class)
@Import(WebConfiguration.class)
class PaymentsControllerTest {

    @Autowired
    MockMvc mvc;
    @MockBean
    ReceivePayment receive;
    @MockBean
    GetPayment getPayment;

    private static String body(String loanId, String amount, String currency) {
        return """
            {"loanId":"%s","amount":{"amount":"%s","currency":"%s"},"receivedOn":"2030-01-15"}
            """.formatted(loanId, amount, currency);
    }

    private static final String LOAN = PaymentFixtures.LOAN.toString();

    @Test
    void receiveAnswers202WithLocationAndTheSagaStatus() throws Exception {
        when(receive.receive(any())).thenReturn(PaymentFixtures.awaitingLoan());

        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k1").contentType(MediaType.APPLICATION_JSON)
                .content(body(LOAN, "150.00", "EUR")))
            .andExpect(status().isAccepted())
            .andExpect(header().string("Location", "/v1/payments/" + PaymentFixtures.PAYMENT))
            .andExpect(jsonPath("$.id").value(PaymentFixtures.PAYMENT.toString()))
            .andExpect(jsonPath("$.amount.amount").value("150.00"))
            .andExpect(jsonPath("$.receivedOn").value("2030-01-15"))
            .andExpect(jsonPath("$.status").value("AWAITING_LOAN"))
            .andExpect(jsonPath("$.refunds.length()").value(0));
        verify(receive).receive(new ReceivePayment.Command(
            new dev.architecturelearner.loanservicing.payments.domain.model.LoanId(PaymentFixtures.LOAN),
            PaymentFixtures.eur("150.00"), java.time.LocalDate.parse("2030-01-15"), "k1"));
    }

    @Test
    void getShowsAppliedExcessAndRefunds() throws Exception {
        when(getPayment.get(any())).thenReturn(PaymentFixtures.completedWithRefund());

        mvc.perform(get("/v1/payments/" + PaymentFixtures.PAYMENT))
            .andExpect(status().isOk())
            .andExpect(jsonPath("$.status").value("COMPLETED"))
            .andExpect(jsonPath("$.applied.amount").value("100.00"))
            .andExpect(jsonPath("$.excess.amount").value("50.00"))
            .andExpect(jsonPath("$.refunds[0].cause").value("EXCESS"))
            .andExpect(jsonPath("$.refunds[0].status").value("ISSUED"));
    }

    @Test
    void missingIdempotencyKeyIs400Validation() throws Exception {
        mvc.perform(post("/v1/payments").contentType(MediaType.APPLICATION_JSON).content(body(LOAN, "1.00", "EUR")))
            .andExpect(status().isBadRequest())
            .andExpect(content().contentTypeCompatibleWith("application/problem+json"))
            .andExpect(jsonPath("$.type").value("/problems/validation"))
            .andExpect(jsonPath("$.code").value("validation"));
        verifyNoInteractions(receive);
    }

    @Test
    void aBodyMissingFieldsIs400Validation() throws Exception {
        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k").contentType(MediaType.APPLICATION_JSON)
                .content("{\"loanId\":\"" + LOAN + "\"}"))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.code").value("validation"));
    }

    @Test
    void anUnknownCurrencyOrMalformedAmountIs400Validation() throws Exception {
        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k").contentType(MediaType.APPLICATION_JSON)
                .content(body(LOAN, "1.00", "ZZZ")))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.code").value("validation"));
        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k").contentType(MediaType.APPLICATION_JSON)
                .content(body(LOAN, "not-a-number", "EUR")))
            .andExpect(status().isBadRequest());
    }

    @Test
    void aMalformedPaymentIdIs400Validation() throws Exception {
        mvc.perform(get("/v1/payments/not-a-uuid"))
            .andExpect(status().isBadRequest())
            .andExpect(jsonPath("$.type").value("/problems/validation"));
    }

    @Test
    void tooManyDecimalsIs422() throws Exception {
        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k").contentType(MediaType.APPLICATION_JSON)
                .content(body(LOAN, "1.005", "EUR")))
            .andExpect(status().isUnprocessableEntity())
            .andExpect(jsonPath("$.type").value("/problems/unprocessable-payment"))
            .andExpect(jsonPath("$.code").value("invalid-payment"));
    }

    @Test
    void anUnknownPaymentIs404() throws Exception {
        when(getPayment.get(any())).thenThrow(new PaymentNotFound("x"));

        mvc.perform(get("/v1/payments/" + PaymentFixtures.PAYMENT))
            .andExpect(status().isNotFound())
            .andExpect(content().contentTypeCompatibleWith("application/problem+json"))
            .andExpect(jsonPath("$.type").value("/problems/payment-not-found"))
            .andExpect(jsonPath("$.code").value("payment-not-found"));
    }

    @Test
    void aKeyReusedWithAnotherBodyIs422() throws Exception {
        when(receive.receive(any())).thenThrow(new IdempotencyConflict("k"));

        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k").contentType(MediaType.APPLICATION_JSON)
                .content(body(LOAN, "1.00", "EUR")))
            .andExpect(status().isUnprocessableEntity())
            .andExpect(jsonPath("$.type").value("/problems/idempotency-conflict"))
            .andExpect(jsonPath("$.code").value("idempotency-conflict"));
    }

    @Test
    void aRaceOnTheSameKeyIs409() throws Exception {
        when(receive.receive(any())).thenThrow(new DuplicateIdempotencyKey("k"));

        mvc.perform(post("/v1/payments").header("Idempotency-Key", "k").contentType(MediaType.APPLICATION_JSON)
                .content(body(LOAN, "1.00", "EUR")))
            .andExpect(status().isConflict())
            .andExpect(jsonPath("$.code").value("duplicate-idempotency-key"));
    }
}
