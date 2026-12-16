package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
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

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(controllers = LoansController.class)
@Import(WebTestBeans.class)
class LoansControllerTest {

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

    @Test
    void originateReturns201WithLocationAndPassesTheCommand() throws Exception {
        Loan loan = TestLoans.draft();
        when(originateLoan.handle(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans").header("Idempotency-Key", "k1")
                        .contentType(MediaType.APPLICATION_JSON).content(TestLoans.originateBody()))
                .andExpect(status().isCreated())
                .andExpect(header().string("Location", "http://localhost/v1/loans/" + loan.id()))
                .andExpect(jsonPath("$.id").value(loan.id().toString()))
                .andExpect(jsonPath("$.state").value("DRAFT"))
                .andExpect(jsonPath("$.principal.amount").value("1200.00"))
                .andExpect(jsonPath("$.principal.currency").value("EUR"))
                .andExpect(jsonPath("$.termMonths").value(12));

        ArgumentCaptor<OriginateLoan.Command> captor = ArgumentCaptor.forClass(OriginateLoan.Command.class);
        verify(originateLoan).handle(captor.capture());
        OriginateLoan.Command command = captor.getValue();
        assertThat(command.borrower().value()).isEqualTo(TestLoans.BORROWER);
        assertThat(command.principal().amount()).isEqualByComparingTo("1200.00");
        assertThat(command.principal().currency()).isEqualTo(TestLoans.EUR);
        assertThat(command.rate().annualPercent()).isEqualByComparingTo(new BigDecimal("6"));
        assertThat(command.term().months()).isEqualTo(12);
        assertThat(command.firstDue()).isEqualTo(LocalDate.parse("2026-02-01"));
    }

    @Test
    void getReturns200AndPassesTheLoanId() throws Exception {
        Loan loan = TestLoans.active();
        when(getLoan.handle(any())).thenReturn(loan);

        mvc.perform(get("/v1/loans/{id}", loan.id()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.id").value(loan.id().toString()))
                .andExpect(jsonPath("$.state").value("ACTIVE"))
                .andExpect(jsonPath("$.outstanding.amount").value("1200.00"));

        verify(getLoan).handle(new GetLoan.Command(loan.id()));
    }

    @Test
    void scheduleReturnsTheInstallments() throws Exception {
        Loan loan = TestLoans.active();
        when(getLoan.handle(any())).thenReturn(loan);

        mvc.perform(get("/v1/loans/{id}/schedule", loan.id()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.loanId").value(loan.id().toString()))
                .andExpect(jsonPath("$.installments.length()").value(12))
                .andExpect(jsonPath("$.installments[0].number").value(1))
                .andExpect(jsonPath("$.installments[0].dueDate").value("2026-02-01"))
                .andExpect(jsonPath("$.installments[0].settled").value(false));
    }

    @Test
    void activateReturns200AndPassesTheLoanId() throws Exception {
        Loan loan = TestLoans.active();
        when(activateLoan.handle(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans/{id}/activation", loan.id()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.state").value("ACTIVE"));

        verify(activateLoan).handle(new ActivateLoan.Command(loan.id()));
    }

    @Test
    void closeReturns200AndPassesTheLoanId() throws Exception {
        Loan loan = TestLoans.active();
        when(closeLoan.handle(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans/{id}/closure", loan.id()).header("Idempotency-Key", "close-1"))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.id").value(loan.id().toString()));

        verify(closeLoan).handle(new CloseLoan.Command(loan.id()));
    }
}
