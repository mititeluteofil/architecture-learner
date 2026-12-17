package dev.architecturelearner.loanservicing.loan.adapter.web;

import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import java.util.UUID;

import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** ADR-0022: the loan payment endpoint moved to payments-service and answers 410 with a pointer. */
@WebMvcTest(controllers = PaymentsController.class)
@Import(WebTestBeans.class)
class PaymentsControllerTest {

    @Autowired
    MockMvc mvc;

    @Test
    void theOldPaymentEndpointAnswers410WithAProblemPointingToPaymentsService() throws Exception {
        mvc.perform(post("/v1/loans/{id}/payments", TestLoans.active().id()).header("Idempotency-Key", "p1")
                        .contentType(MediaType.APPLICATION_JSON)
                        .content("""
                                {"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}"""))
                .andExpect(status().isGone())
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value("/problems/payments-moved"))
                .andExpect(jsonPath("$.code").value("payments-moved"))
                .andExpect(jsonPath("$.status").value(410))
                .andExpect(jsonPath("$.detail").value(org.hamcrest.Matchers.containsString("POST /v1/payments")))
                .andExpect(jsonPath("$.paymentsEndpoint").value("POST /v1/payments"));
    }

    @Test
    void itAnswers410WhateverTheRequestLooksLike() throws Exception {
        mvc.perform(post("/v1/loans/{id}/payments", UUID.randomUUID()))
                .andExpect(status().isGone())
                .andExpect(jsonPath("$.code").value("payments-moved"));
    }
}
