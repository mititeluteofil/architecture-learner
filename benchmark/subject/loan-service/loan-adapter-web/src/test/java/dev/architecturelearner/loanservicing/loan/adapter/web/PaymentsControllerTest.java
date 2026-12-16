package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(controllers = PaymentsController.class)
@Import(WebTestBeans.class)
class PaymentsControllerTest {

    @Autowired
    MockMvc mvc;
    @MockBean
    ApplyPayment applyPayment;

    @Test
    void paymentReturns200WithTheApplicationAndPassesTheCommand() throws Exception {
        Loan loan = TestLoans.active();
        Money paid = new Money(new BigDecimal("100.00"), TestLoans.EUR);
        PaymentApplication result = new PaymentApplication(new PaymentId(UUID.randomUUID()), paid,
                Money.zero(TestLoans.EUR), List.of());
        when(applyPayment.handle(any())).thenReturn(result);

        mvc.perform(post("/v1/loans/{id}/payments", loan.id()).header("Idempotency-Key", "p1")
                        .contentType(MediaType.APPLICATION_JSON)
                        .content("""
                                {"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}"""))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.paymentId").value(result.paymentId().toString()))
                .andExpect(jsonPath("$.applied.amount").value("100.00"))
                .andExpect(jsonPath("$.excess.amount").value("0.00"))
                .andExpect(jsonPath("$.allocations").isEmpty());

        ArgumentCaptor<ApplyPayment.Command> captor = ArgumentCaptor.forClass(ApplyPayment.Command.class);
        verify(applyPayment).handle(captor.capture());
        ApplyPayment.Command command = captor.getValue();
        assertThat(command.loanId()).isEqualTo(loan.id());
        assertThat(command.paymentId()).isNotNull();
        assertThat(command.amount()).isEqualTo(paid);
        assertThat(command.on()).isEqualTo(LocalDate.parse("2026-02-01"));
    }
}
