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

import java.time.LocalDate;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.get;
import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.header;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

@WebMvcTest(LoansController.class)
@Import(WebTestSupport.class)
class LoansControllerTest {

    private static final String ORIGINATE = """
            {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":12,"firstDueDate":"2030-02-01"}
            """.formatted("0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60");

    /** Fresh per test: the context, and so the idempotency store, is shared between tests. */
    private final String key = java.util.UUID.randomUUID().toString();

    @Autowired MockMvc mvc;
    @MockBean OriginateLoan originateLoan;
    @MockBean GetLoan getLoan;
    @MockBean ActivateLoan activateLoan;
    @MockBean CloseLoan closeLoan;

    @Test
    void originateReturns201WithLocationAndSendsTheCommand() throws Exception {
        Loan loan = WebTestSupport.draftLoan();
        when(originateLoan.execute(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(ORIGINATE))
                .andExpect(status().isCreated())
                .andExpect(header().string("Location", "/v1/loans/" + loan.id()))
                .andExpect(jsonPath("$.id").value(loan.id().toString()))
                .andExpect(jsonPath("$.state").value("DRAFT"))
                .andExpect(jsonPath("$.principal.amount").value("1000.00"))
                .andExpect(jsonPath("$.outstanding.currency").value("EUR"));

        ArgumentCaptor<OriginateLoan.Command> captor = ArgumentCaptor.forClass(OriginateLoan.Command.class);
        verify(originateLoan).execute(captor.capture());
        OriginateLoan.Command command = captor.getValue();
        assertThat(command.principal().amount()).isEqualByComparingTo("1000.00");
        assertThat(command.principal().currency().getCurrencyCode()).isEqualTo("EUR");
        assertThat(command.term().months()).isEqualTo(12);
        assertThat(command.rate().annualPercent()).isEqualByComparingTo("12");
        assertThat(command.firstDue()).isEqualTo(LocalDate.of(2030, 2, 1));
    }

    @Test
    void originateWithoutIdempotencyKeyIs400() throws Exception {
        mvc.perform(post("/v1/loans").contentType(MediaType.APPLICATION_JSON).content(ORIGINATE))
                .andExpect(status().isBadRequest())
                .andExpect(jsonPath("$.type").value("/problems/validation"))
                .andExpect(jsonPath("$.code").value("validation"));
        verifyNoInteractions(originateLoan);
    }

    @Test
    void replayWithTheSameKeyRunsTheUseCaseOnce() throws Exception {
        Loan loan = WebTestSupport.draftLoan();
        when(originateLoan.execute(any())).thenReturn(loan);

        for (int i = 0; i < 2; i++) {
            mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                            .contentType(MediaType.APPLICATION_JSON).content(ORIGINATE))
                    .andExpect(status().isCreated())
                    .andExpect(header().string("Location", "/v1/loans/" + loan.id()))
                    .andExpect(jsonPath("$.id").value(loan.id().toString()));
        }
        verify(originateLoan, times(1)).execute(any());
    }

    @Test
    void sameKeyWithADifferentBodyIs422() throws Exception {
        when(originateLoan.execute(any())).thenReturn(WebTestSupport.draftLoan());
        mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(ORIGINATE)).andExpect(status().isCreated());

        mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(ORIGINATE.replace("1000.00", "999.00")))
                .andExpect(status().isUnprocessableEntity())
                .andExpect(jsonPath("$.type").value("/problems/idempotency-conflict"));
        verify(originateLoan, times(1)).execute(any());
    }

    @Test
    void whitespaceInTheBodyDoesNotChangeTheHash() throws Exception {
        when(originateLoan.execute(any())).thenReturn(WebTestSupport.draftLoan());
        mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                .contentType(MediaType.APPLICATION_JSON).content(ORIGINATE)).andExpect(status().isCreated());
        mvc.perform(post("/v1/loans").header("Idempotency-Key", key)
                        .contentType(MediaType.APPLICATION_JSON).content(ORIGINATE.replace("\n", "").replace(" ", "")))
                .andExpect(status().isCreated());
        verify(originateLoan, times(1)).execute(any());
    }

    @Test
    void getReturnsTheLoanAndTheSchedule() throws Exception {
        Loan loan = WebTestSupport.draftLoan();
        when(getLoan.execute(any())).thenReturn(loan);

        mvc.perform(get("/v1/loans/{id}", loan.id()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.id").value(loan.id().toString()))
                .andExpect(jsonPath("$.annualInterestRatePercent").value("12"))
                .andExpect(jsonPath("$.termMonths").value(12));
        mvc.perform(get("/v1/loans/{id}/schedule", loan.id()))
                .andExpect(status().isOk())
                .andExpect(jsonPath("$.loanId").value(loan.id().toString()))
                .andExpect(jsonPath("$.installments.length()").value(12))
                .andExpect(jsonPath("$.installments[0].number").value(1))
                .andExpect(jsonPath("$.installments[0].dueDate").value("2030-02-01"))
                .andExpect(jsonPath("$.installments[0].settled").value(false));
    }

    @Test
    void activateAndCloseReturn200() throws Exception {
        Loan loan = WebTestSupport.draftLoan();
        when(activateLoan.execute(any())).thenReturn(loan);
        when(closeLoan.execute(any())).thenReturn(loan);

        mvc.perform(post("/v1/loans/{id}/activation", loan.id())).andExpect(status().isOk());
        mvc.perform(post("/v1/loans/{id}/closure", loan.id())).andExpect(status().isOk());

        ArgumentCaptor<ActivateLoan.Command> captor = ArgumentCaptor.forClass(ActivateLoan.Command.class);
        verify(activateLoan).execute(captor.capture());
        assertThat(captor.getValue().loanId()).isEqualTo(loan.id());
        verify(closeLoan).execute(any());
    }

    @Test
    void theSameKeyOnAnotherLoanOrOperationIsNotAReplay() throws Exception {
        Loan a = WebTestSupport.draftLoan();
        Loan b = WebTestSupport.draftLoan();
        when(activateLoan.execute(any())).thenReturn(a);
        when(closeLoan.execute(any())).thenReturn(a);

        mvc.perform(post("/v1/loans/{id}/activation", a.id()).header("Idempotency-Key", key)).andExpect(status().isOk());
        mvc.perform(post("/v1/loans/{id}/activation", b.id()).header("Idempotency-Key", key)).andExpect(status().isOk());
        mvc.perform(post("/v1/loans/{id}/closure", a.id()).header("Idempotency-Key", key)).andExpect(status().isOk());
        verify(activateLoan, times(2)).execute(any());
        verify(closeLoan, times(1)).execute(any());
    }
}
