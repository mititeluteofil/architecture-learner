package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.Status;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import io.restassured.module.mockmvc.RestAssuredMockMvc;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.web.context.WebApplicationContext;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.when;

/**
 * Base class of the generated producer tests for {@code contracts/scc/payments-service/http} (ADR-0025). The web
 * adapter runs for real; the use cases behind it are mocks that answer the states the contracts describe.
 */
@WebMvcTest(PaymentsController.class)
@Import(WebTestSupport.class)
public abstract class PaymentsHttpContractBase {

    private static final UUID LOAN = UUID.fromString("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static final UUID COMPLETED = UUID.fromString("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c");
    private static final Currency EUR = Currency.getInstance("EUR");

    @Autowired WebApplicationContext context;
    @MockBean ReceivePayment receivePayment;
    @MockBean GetPayment getPayment;

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    @BeforeEach
    void setUp() {
        RestAssuredMockMvc.webAppContextSetup(context);

        Payment received = new Payment(PaymentId.newId(), new LoanId(LOAN), eur("400.00"), LocalDate.of(2030, 1, 10),
                null, null, null);
        when(receivePayment.execute(any())).thenReturn(new GetPayment.View(received, Status.AWAITING_LOAN, null));

        Payment completed = new Payment(new PaymentId(COMPLETED), new LoanId(LOAN), eur("400.00"),
                LocalDate.of(2030, 1, 10), eur("350.00"), eur("50.00"), null);
        when(getPayment.execute(new PaymentId(COMPLETED)))
                .thenReturn(new GetPayment.View(completed, Status.COMPLETED, eur("50.00")));
        when(getPayment.execute(new PaymentId(UUID.fromString("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a99"))))
                .thenThrow(new PaymentNotFound("Payment not found"));
    }
}
