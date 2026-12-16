package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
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

import java.math.BigDecimal;
import java.util.List;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.EUR;
import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.draftLoan;
import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.originateJson;
import static dev.architecturelearner.loanservicing.loan.web.WebTestSupport.paymentJson;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(LoansController.class)
@Import(WebTestSupport.class)
class LoansControllerTest {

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
    void originateReturns201WithLocationAndMoneyAsString() throws Exception {
        Loan loan = draftLoan();
        when(originate.originate(any())).thenReturn(loan.id());
        when(getLoan.get(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans").header("Idempotency-Key", "k1")
                .contentType(MediaType.APPLICATION_JSON).content(originateJson("1250.00")))
            .andExpect(status().isCreated())
            .andExpect(header().string("Location", "/v1/loans/" + loan.id()))
            .andExpect(jsonPath("$.id").value(loan.id().toString()))
            .andExpect(jsonPath("$.principal.amount").value("1250.00"))
            .andExpect(jsonPath("$.principal.currency").value("EUR"))
            .andExpect(jsonPath("$.state").value("DRAFT"));
    }

    @Test
    void replayWithSameKeyAndBodyReturnsStoredResponseWithoutRunningTheUseCaseAgain() throws Exception {
        Loan loan = draftLoan();
        when(originate.originate(any())).thenReturn(loan.id());
        when(getLoan.get(any())).thenReturn(loan);
        String body = originateJson("1250.00");

        for (int i = 0; i < 2; i++) {
            mvc.perform(post("/v1/loans").header("Idempotency-Key", "replay")
                    .contentType(MediaType.APPLICATION_JSON).content(body))
                .andExpect(status().isCreated())
                .andExpect(header().string("Location", "/v1/loans/" + loan.id()));
        }

        verify(originate, times(1)).originate(any());
    }

    @Test
    void getReturnsTheLoan() throws Exception {
        Loan loan = draftLoan();
        when(getLoan.get(any())).thenReturn(loan);

        mvc.perform(get("/v1/loans/" + loan.id()))
            .andExpect(status().isOk())
            .andExpect(jsonPath("$.outstandingBalance.amount").value("1250.00"))
            .andExpect(jsonPath("$.termMonths").value(3));
    }

    @Test
    void scheduleReturnsInstallments() throws Exception {
        Loan loan = draftLoan();
        when(getLoan.get(any())).thenReturn(loan);

        mvc.perform(get("/v1/loans/" + loan.id() + "/schedule"))
            .andExpect(status().isOk())
            .andExpect(jsonPath("$.loanId").value(loan.id().toString()))
            .andExpect(jsonPath("$.installments.length()").value(3))
            .andExpect(jsonPath("$.installments[0].dueDate").value("2030-01-01"));
    }

    @Test
    void activationReturnsTheLoan() throws Exception {
        Loan loan = draftLoan();
        when(getLoan.get(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans/" + loan.id() + "/activation"))
            .andExpect(status().isOk())
            .andExpect(jsonPath("$.id").value(loan.id().toString()));
        verify(activate).activate(new ActivateLoan.Command(loan.id()));
    }

    @Test
    void paymentReturnsAllocation() throws Exception {
        Loan loan = draftLoan();
        Money applied = new Money(new BigDecimal("100"), EUR);
        when(applyPayment.apply(any())).thenReturn(new PaymentApplication(
            new PaymentId(UUID.randomUUID()), applied, Money.zero(EUR), List.of()));

        mvc.perform(post("/v1/loans/" + loan.id() + "/payments").header("Idempotency-Key", "pay-1")
                .contentType(MediaType.APPLICATION_JSON).content(paymentJson("100.00")))
            .andExpect(status().isOk())
            .andExpect(jsonPath("$.applied.amount").value("100.00"))
            .andExpect(jsonPath("$.excess.amount").value("0.00"));
    }

    @Test
    void closureReturnsTheLoan() throws Exception {
        Loan loan = draftLoan();
        when(getLoan.get(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans/" + loan.id() + "/closure"))
            .andExpect(status().isOk());
        verify(close).close(new CloseLoan.Command(loan.id()));
    }
}
