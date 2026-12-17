package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.Status;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;
import org.springframework.test.web.servlet.ResultActions;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(PaymentsController.class)
@Import(WebTestSupport.class)
class PaymentsControllerTest {

    private static final UUID LOAN = UUID.fromString("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static final Currency EUR = Currency.getInstance("EUR");
    private static final String BODY = "{\"loanId\":\"" + LOAN
            + "\",\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"},\"receivedOn\":\"2030-01-10\"}";

    /** Fresh per test: the context, and so the idempotency store, is shared between tests. */
    private final String key = UUID.randomUUID().toString();

    @Autowired MockMvc mvc;
    @MockBean ReceivePayment receivePayment;
    @MockBean GetPayment getPayment;

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private static GetPayment.View view(Status status) {
        Payment payment = new Payment(PaymentId.newId(), new LoanId(LOAN), eur("400.00"), LocalDate.of(2030, 1, 10),
                null, null, null);
        return new GetPayment.View(payment, status, null);
    }

    private ResultActions submit(String body, String idempotencyKey) throws Exception {
        var request = post("/v1/payments").contentType(MediaType.APPLICATION_JSON).content(body);
        return mvc.perform(idempotencyKey == null ? request : request.header("Idempotency-Key", idempotencyKey));
    }

    private static void problem(ResultActions result, int status, String type, String code) throws Exception {
        result.andExpect(status().is(status))
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value(type))
                .andExpect(jsonPath("$.status").value(status))
                .andExpect(jsonPath("$.code").value(code));
    }

    @Test
    void aPaymentIsAccepted202WithALocationAndTheCommand() throws Exception {
        var created = view(Status.AWAITING_LOAN);
        when(receivePayment.execute(any())).thenReturn(created);

        submit(BODY, key).andExpect(status().isAccepted())
                .andExpect(header().string("Location", "/v1/payments/" + created.payment().id()))
                .andExpect(jsonPath("$.id").value(created.payment().id().toString()))
                .andExpect(jsonPath("$.status").value("AWAITING_LOAN"))
                .andExpect(jsonPath("$.amount.amount").value("400.00"))
                .andExpect(jsonPath("$.loanId").value(LOAN.toString()));

        ArgumentCaptor<ReceivePayment.Command> captor = ArgumentCaptor.forClass(ReceivePayment.Command.class);
        verify(receivePayment).execute(captor.capture());
        assertThat(captor.getValue().loanId()).isEqualTo(new LoanId(LOAN));
        assertThat(captor.getValue().amount()).isEqualTo(eur("400.00"));
        assertThat(captor.getValue().receivedOn()).isEqualTo(LocalDate.of(2030, 1, 10));
    }

    @Test
    void receivedOnIsOptional() throws Exception {
        when(receivePayment.execute(any())).thenReturn(view(Status.AWAITING_LOAN));

        submit(BODY.replace(",\"receivedOn\":\"2030-01-10\"", ""), key).andExpect(status().isAccepted());

        ArgumentCaptor<ReceivePayment.Command> captor = ArgumentCaptor.forClass(ReceivePayment.Command.class);
        verify(receivePayment).execute(captor.capture());
        assertThat(captor.getValue().receivedOn()).isNull();
    }

    @Test
    void aReplayRunsTheUseCaseOnceAndReturnsTheSamePayment() throws Exception {
        when(receivePayment.execute(any())).thenReturn(view(Status.AWAITING_LOAN));

        String first = submit(BODY, key).andExpect(status().isAccepted()).andReturn().getResponse()
                .getContentAsString();
        var second = submit(BODY, key).andExpect(status().isAccepted()).andReturn().getResponse();

        assertThat(second.getContentAsString()).isEqualTo(first);
        assertThat(second.getHeader("Location")).isNotNull();
        verify(receivePayment, times(1)).execute(any());
    }

    @Test
    void anotherBodyWithTheSameKeyIs422() throws Exception {
        when(receivePayment.execute(any())).thenReturn(view(Status.AWAITING_LOAN));
        submit(BODY, key).andExpect(status().isAccepted());

        problem(submit(BODY.replace("400.00", "401.00"), key), 422, "/problems/idempotency-conflict",
                "idempotency-conflict");
        verify(receivePayment, times(1)).execute(any());
    }

    @Test
    void aMissingKeyIs400() throws Exception {
        problem(submit(BODY, null), 400, "/problems/validation", "validation");
        verifyNoInteractions(receivePayment);
    }

    @Test
    void aNegativeAmountIs422() throws Exception {
        problem(submit(BODY.replace("400.00", "-5.00"), key), 422, "/problems/invalid-payment", "invalid-payment");
    }

    @Test
    void anOverPreciseAmountIs422() throws Exception {
        problem(submit(BODY.replace("400.00", "10.001"), key), 422, "/problems/invalid-payment", "invalid-payment");
    }

    @Test
    void theDomainsRefusalIs422() throws Exception {
        when(receivePayment.execute(any())).thenThrow(new InvalidPayment("A payment must be positive"));

        problem(submit(BODY.replace("400.00", "0.00"), key), 422, "/problems/invalid-payment", "invalid-payment");
    }

    @Test
    void aNumericAmountIs400() throws Exception {
        problem(submit(BODY.replace("\"400.00\"", "400.00"), key), 400, "/problems/validation", "validation");
    }

    @Test
    void anUnknownCurrencyIs400() throws Exception {
        problem(submit(BODY.replace("EUR", "ZZZ"), key), 400, "/problems/validation", "validation");
    }

    @Test
    void aMissingLoanIdIs400() throws Exception {
        problem(submit(BODY.replace("\"loanId\":\"" + LOAN + "\",", ""), key), 400, "/problems/validation",
                "validation");
    }

    @Test
    void malformedJsonIs400() throws Exception {
        problem(submit("{", key), 400, "/problems/validation", "validation");
    }

    @Test
    void aPaymentIsReadWithItsStatusAndOutcome() throws Exception {
        Payment payment = new Payment(PaymentId.newId(), new LoanId(LOAN), eur("400.00"), LocalDate.of(2030, 1, 10),
                eur("350.00"), eur("50.00"), null);
        when(getPayment.execute(payment.id())).thenReturn(new GetPayment.View(payment, Status.COMPLETED, eur("50.00")));

        mvc.perform(get("/v1/payments/{id}", payment.id()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.status").value("COMPLETED"))
                .andExpect(jsonPath("$.applied.amount").value("350.00"))
                .andExpect(jsonPath("$.refunded.amount").value("50.00"))
                .andExpect(jsonPath("$.rejectionReason").doesNotExist());
    }

    @Test
    void aRejectedPaymentShowsWhy() throws Exception {
        Payment payment = new Payment(PaymentId.newId(), new LoanId(LOAN), eur("400.00"), LocalDate.of(2030, 1, 10),
                null, null, RejectionReason.LOAN_CLOSED);
        when(getPayment.execute(payment.id())).thenReturn(new GetPayment.View(payment, Status.REFUNDED, eur("400.00")));

        mvc.perform(get("/v1/payments/{id}", payment.id()))
                .andExpect(jsonPath("$.status").value("REFUNDED"))
                .andExpect(jsonPath("$.rejectionReason").value("LOAN_CLOSED"))
                .andExpect(jsonPath("$.refunded.amount").value("400.00"));
    }

    @Test
    void anUnknownPaymentIs404() throws Exception {
        when(getPayment.execute(any())).thenThrow(new PaymentNotFound("nope"));

        problem(mvc.perform(get("/v1/payments/{id}", UUID.randomUUID())), 404, "/problems/payment-not-found",
                "payment-not-found");
    }

    @Test
    void aMalformedPaymentIdIs400() throws Exception {
        problem(mvc.perform(get("/v1/payments/{id}", "not-a-uuid")), 400, "/problems/validation", "validation");
    }

    @Test
    void anUnexpectedFailureIs500WithoutLeakingTheMessage() throws Exception {
        when(getPayment.execute(any())).thenThrow(new IllegalStateException("secret internals"));

        problem(mvc.perform(get("/v1/payments/{id}", UUID.randomUUID())), 500, "/problems/internal-error",
                "internal-error");
        mvc.perform(get("/v1/payments/{id}", UUID.randomUUID()))
                .andExpect(jsonPath("$.detail").value("An unexpected error occurred"));
    }
}
