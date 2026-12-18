package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.model.InstallmentAllocation;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(PaymentsController.class)
@Import(WebTestSupport.class)
class PaymentsControllerTest {

    private static final LoanId LOAN = LoanId.newId();
    private static final Currency EUR = Currency.getInstance("EUR");
    private static final String BODY = "{\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"}}";

    /** Fresh per test: the context, and so the idempotency store, is shared between tests. */
    private final String key = java.util.UUID.randomUUID().toString();

    @Autowired MockMvc mvc;
    @MockBean ApplyPayment applyPayment;

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private void stubPayment() {
        when(applyPayment.execute(any())).thenAnswer(inv -> new PaymentApplication(
                ((ApplyPayment.Command) inv.getArgument(0)).paymentId(), eur("400.00"), eur("0.00"),
                List.of(new InstallmentAllocation(1, eur("10.00"), eur("83.33")))));
    }

    @Test
    void paymentReturns200AndSendsTheCommand() throws Exception {
        stubPayment();
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(BODY))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.applied.amount").value("400.00"))
                .andExpect(jsonPath("$.excess.amount").value("0.00"))
                .andExpect(jsonPath("$.lines[0].installmentNumber").value(1))
                .andExpect(jsonPath("$.lines[0].principal.amount").value("83.33"));

        ArgumentCaptor<ApplyPayment.Command> captor = ArgumentCaptor.forClass(ApplyPayment.Command.class);
        verify(applyPayment).execute(captor.capture());
        assertThat(captor.getValue().loanId()).isEqualTo(LOAN);
        assertThat(captor.getValue().amount()).isEqualTo(eur("400.00"));
        assertThat(captor.getValue().paymentId()).isNotNull();
    }

    @Test
    void missingKeyIs400() throws Exception {
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).contentType(MediaType.APPLICATION_JSON).content(BODY))
                .andExpect(status().isBadRequest())
                .andExpect(jsonPath("$.code").value("validation"));
        verifyNoInteractions(applyPayment);
    }

    @Test
    void replayRunsTheUseCaseOnceAndReturnsTheSamePaymentId() throws Exception {
        stubPayment();
        String first = mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(BODY))
                .andExpect(status().isOk()).andReturn().getResponse().getContentAsString();
        String second = mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(BODY))
                .andExpect(status().isOk()).andReturn().getResponse().getContentAsString();

        assertThat(second).isEqualTo(first);
        verify(applyPayment, times(1)).execute(any());
    }

    @Test
    void differentBodyWithTheSameKeyIs422() throws Exception {
        stubPayment();
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(BODY)).andExpect(status().isOk());
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(BODY.replace("400.00", "401.00")))
                .andExpect(status().isUnprocessableEntity())
                .andExpect(jsonPath("$.type").value("/problems/idempotency-conflict"))
                .andExpect(jsonPath("$.code").value("idempotency-conflict"));
        verify(applyPayment, times(1)).execute(any());
    }
}
