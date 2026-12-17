package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.PaymentView;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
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
import java.time.Instant;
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

@WebMvcTest(controllers = PaymentsController.class)
@Import(WebTestBeans.class)
class PaymentsControllerTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final UUID LOAN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1");
    private static final String BODY = """
            {"loanId":"%s","amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-03-01"}""".formatted(LOAN);

    @Autowired
    MockMvc mvc;
    @MockBean
    ReceivePayment receivePayment;
    @MockBean
    GetPayment getPayment;

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private static PaymentView view(SagaState state) {
        return new PaymentView(UUID.randomUUID(), LOAN, eur("100.00"), LocalDate.parse("2026-03-01"), state);
    }

    private static SagaState awaiting() {
        return new SagaState.AwaitingLoan(UUID.randomUUID(), 1, Instant.parse("2026-03-01T10:05:00Z"));
    }

    private ResultActions submit(String key, String body) throws Exception {
        var request = post("/v1/payments").contentType(MediaType.APPLICATION_JSON).content(body);
        return mvc.perform(key == null ? request : request.header("Idempotency-Key", key));
    }

    private static void problem(ResultActions result, int status, String type, String code) throws Exception {
        result.andExpect(status().is(status))
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value("/problems/" + type))
                .andExpect(jsonPath("$.code").value(code))
                .andExpect(jsonPath("$.status").value(status));
    }

    @Test
    void aPaymentIsAccepted202WithLocationAndItsStatus() throws Exception {
        PaymentView view = view(awaiting());
        when(receivePayment.handle(any())).thenReturn(view);

        submit(UUID.randomUUID().toString(), BODY)
                .andExpect(status().isAccepted())
                .andExpect(header().string("Location", "http://localhost/v1/payments/" + view.paymentId()))
                .andExpect(jsonPath("$.paymentId").value(view.paymentId().toString()))
                .andExpect(jsonPath("$.loanId").value(LOAN.toString()))
                .andExpect(jsonPath("$.amount.amount").value("100.00"))
                .andExpect(jsonPath("$.status").value("AWAITING_LOAN"));

        ArgumentCaptor<ReceivePayment.Command> captor = ArgumentCaptor.forClass(ReceivePayment.Command.class);
        verify(receivePayment).handle(captor.capture());
        assertThat(captor.getValue().loanId()).isEqualTo(LOAN);
        assertThat(captor.getValue().amount()).isEqualTo(eur("100.00"));
        assertThat(captor.getValue().receivedOn()).isEqualTo(LocalDate.parse("2026-03-01"));
    }

    @Test
    void aReplayWithTheSameKeyAnswersTheSameAndStartsOneSaga() throws Exception {
        when(receivePayment.handle(any())).thenAnswer(inv -> view(awaiting()));
        String key = UUID.randomUUID().toString();

        String first = submit(key, BODY).andExpect(status().isAccepted()).andReturn().getResponse().getContentAsString();
        String second = submit(key, BODY).andExpect(status().isAccepted()).andReturn().getResponse().getContentAsString();

        assertThat(second).isEqualTo(first);
        verify(receivePayment, times(1)).handle(any());
    }

    @Test
    void theSameKeyWithAnotherBodyIs422IdempotencyConflict() throws Exception {
        when(receivePayment.handle(any())).thenAnswer(inv -> view(awaiting()));
        String key = UUID.randomUUID().toString();
        submit(key, BODY).andExpect(status().isAccepted());

        problem(submit(key, BODY.replace("100.00", "200.00")), 422, "idempotency-conflict", "idempotency-conflict");
        verify(receivePayment, times(1)).handle(any());
    }

    @Test
    void aFailedRequestIsNotStoredSoTheKeyCanBeRetried() throws Exception {
        when(receivePayment.handle(any())).thenThrow(new InvalidPayment("nope")).thenAnswer(inv -> view(awaiting()));
        String key = UUID.randomUUID().toString();

        submit(key, BODY).andExpect(status().isUnprocessableEntity());
        submit(key, BODY).andExpect(status().isAccepted());
    }

    @Test
    void aMissingIdempotencyKeyIs400() throws Exception {
        problem(submit(null, BODY), 400, "validation", "validation");
        verifyNoInteractions(receivePayment);
    }

    @Test
    void aMalformedAmountIs400() throws Exception {
        problem(submit("k", BODY.replace("100.00", "abc")), 400, "validation", "validation");
        verifyNoInteractions(receivePayment);
    }

    @Test
    void aNumericAmountIsRejectedNotCoercedToAString() throws Exception {
        problem(submit("k", BODY.replace("\"100.00\"", "100.00")), 400, "validation", "validation");
        verifyNoInteractions(receivePayment);
    }

    @Test
    void aMissingLoanIdIs400() throws Exception {
        problem(submit("k", BODY.replace("\"loanId\":\"" + LOAN + "\",", "")), 400, "validation", "validation");
    }

    @Test
    void unreadableJsonIs400() throws Exception {
        problem(submit("k", "{not json"), 400, "validation", "validation");
    }

    @Test
    void anUnknownCurrencyIs400() throws Exception {
        problem(submit("k", BODY.replace("EUR", "ZZZ")), 400, "validation", "validation");
    }

    @Test
    void tooManyDecimalsAre422() throws Exception {
        problem(submit("k", BODY.replace("100.00", "100.001")), 422, "invalid-amount", "invalid-amount");
        verifyNoInteractions(receivePayment);
    }

    @Test
    void aPaymentTheDomainRefusesIs422() throws Exception {
        when(receivePayment.handle(any())).thenThrow(new InvalidPayment("Payment must be positive"));
        problem(submit("k", BODY), 422, "invalid-amount", "invalid-amount");
    }

    @Test
    void getShowsACompletedPaymentWithItsRefund() throws Exception {
        PaymentView view = view(new SagaState.Completed(eur("80.00"), eur("20.00")));
        when(getPayment.handle(new GetPayment.Query(view.paymentId()))).thenReturn(view);

        mvc.perform(get("/v1/payments/{id}", view.paymentId()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.status").value("COMPLETED"))
                .andExpect(jsonPath("$.applied.amount").value("80.00"))
                .andExpect(jsonPath("$.refunded.amount").value("20.00"));
    }

    @Test
    void getShowsARefundedPaymentWithTheReason() throws Exception {
        PaymentView view = view(new SagaState.Refunded(eur("100.00"), RejectionReason.LOAN_CLOSED));
        when(getPayment.handle(any())).thenReturn(view);

        mvc.perform(get("/v1/payments/{id}", view.paymentId()))
                .andExpect(jsonPath("$.status").value("REFUNDED"))
                .andExpect(jsonPath("$.reason").value("LOAN_CLOSED"))
                .andExpect(jsonPath("$.refunded.amount").value("100.00"));
    }

    @Test
    void anUnknownPaymentIs404() throws Exception {
        UUID id = UUID.randomUUID();
        when(getPayment.handle(any())).thenThrow(new PaymentNotFound(id));

        problem(mvc.perform(get("/v1/payments/{id}", id)), 404, "payment-not-found", "payment-not-found");
    }

    @Test
    void aBadUuidInThePathIs400() throws Exception {
        problem(mvc.perform(get("/v1/payments/not-a-uuid")), 400, "validation", "validation");
    }
}
