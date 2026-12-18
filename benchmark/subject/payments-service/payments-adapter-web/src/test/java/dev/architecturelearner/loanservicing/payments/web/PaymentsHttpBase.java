package dev.architecturelearner.loanservicing.payments.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import io.restassured.module.mockmvc.RestAssuredMockMvc;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.web.context.WebApplicationContext;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.when;

/**
 * Base class of the generated producer tests in contracts/scc/payments-http: the real controller, mapper, advice and
 * JSON configuration over MockMvc, with the two use cases answering like the real services do for these inputs.
 */
@WebMvcTest(PaymentsController.class)
@Import(WebConfiguration.class)
public abstract class PaymentsHttpBase {

    @Autowired
    WebApplicationContext context;
    @MockBean
    ReceivePayment receive;
    @MockBean
    GetPayment get;

    @BeforeEach
    void setUp() {
        when(receive.receive(any())).thenAnswer(invocation -> {
            ReceivePayment.Command command = invocation.getArgument(0);
            if (!command.amount().isPositive()) {
                throw new InvalidPayment("The amount must be positive, got "
                    + command.amount().amount().toPlainString());
            }
            return PaymentFixtures.awaitingLoan();
        });
        when(get.get(any())).thenAnswer(invocation -> {
            GetPayment.Query query = invocation.getArgument(0);
            if (!query.id().value().equals(PaymentFixtures.PAYMENT)) {
                throw new PaymentNotFound(query.id().toString());
            }
            return PaymentFixtures.completedWithRefund();
        });
        RestAssuredMockMvc.webAppContextSetup(context);
    }
}
