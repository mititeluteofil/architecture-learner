package dev.architecturelearner.loanservicing.loan.adapter.web;

import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.context.annotation.Import;
import org.springframework.http.MediaType;
import org.springframework.test.web.servlet.MockMvc;

import static org.springframework.test.web.servlet.request.MockMvcRequestBuilders.post;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.content;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.jsonPath;
import static org.springframework.test.web.servlet.result.MockMvcResultMatchers.status;

/** P6: payment intake moved to payments-service, so the old route only answers 410 (ADR-0022). */
@WebMvcTest(PaymentsController.class)
@Import(WebTestSupport.class)
class PaymentsControllerTest {

    private static final String LOAN = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
    private static final String BODY = "{\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"}}";

    @Autowired MockMvc mvc;

    @Test
    void theOldPaymentRouteIs410GoneWithProblemDetails() throws Exception {
        mvc.perform(post("/v1/loans/{id}/payments", LOAN).header("Idempotency-Key", "k-1")
                        .contentType(MediaType.APPLICATION_JSON).content(BODY))
                .andExpect(status().isGone())
                .andExpect(content().contentTypeCompatibleWith(MediaType.APPLICATION_PROBLEM_JSON))
                .andExpect(jsonPath("$.type").value("/problems/payments-moved"))
                .andExpect(jsonPath("$.status").value(410))
                .andExpect(jsonPath("$.code").value("payments-moved"))
                .andExpect(jsonPath("$.replacement").value("POST /v1/payments"));
    }

    @Test
    void itIsGoneWithoutAKeyOrABodyToo() throws Exception {
        mvc.perform(post("/v1/loans/{id}/payments", LOAN))
                .andExpect(status().isGone())
                .andExpect(jsonPath("$.code").value("payments-moved"));
    }
}
