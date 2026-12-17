package dev.architecturelearner.loanservicing.payments.adapter.web.contract;

import dev.architecturelearner.loanservicing.payments.adapter.web.PaymentsController;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.PaymentView;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import io.restassured.module.mockmvc.RestAssuredMockMvc;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.web.servlet.WebMvcTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.web.context.WebApplicationContext;

import java.math.BigDecimal;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.when;

/**
 * Producer side of the HTTP contracts (ADR-0025): the real controller, advice and idempotency filter with the use
 * cases stubbed to the states the contracts describe. The generated tests extend this class.
 */
@WebMvcTest(controllers = PaymentsController.class)
@Import(ContractTestBeans.class)
public abstract class PaymentsHttpContractBase {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final UUID LOAN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1");
    private static final UUID ACCEPTED = UUID.fromString("0190a1b2-0000-7000-8000-0000000000b1");
    private static final UUID KNOWN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000b2");
    private static final UUID UNKNOWN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000ff");

    @Autowired
    WebApplicationContext context;
    @MockBean
    ReceivePayment receivePayment;
    @MockBean
    GetPayment getPayment;

    @BeforeEach
    void setUp() {
        RestAssuredMockMvc.webAppContextSetup(context);

        when(receivePayment.handle(any())).thenAnswer(call -> {
            ReceivePayment.Command command = call.getArgument(0);
            if (command.amount().amount().signum() <= 0) {
                throw new InvalidPayment("A payment must be positive");
            }
            return new PaymentView(ACCEPTED, command.loanId(), command.amount(), command.receivedOn(),
                    new SagaState.AwaitingLoan(UUID.randomUUID(), 1, Instant.parse("2026-03-01T10:05:00Z")));
        });
        when(getPayment.handle(new GetPayment.Query(KNOWN))).thenReturn(new PaymentView(KNOWN, LOAN,
                new Money(new BigDecimal("100.00"), EUR), LocalDate.parse("2026-03-01"), new SagaState.Completed(new Money(new BigDecimal("100.00"), EUR), new Money(BigDecimal.ZERO.setScale(2), EUR))));
        when(getPayment.handle(new GetPayment.Query(UNKNOWN))).thenThrow(new PaymentNotFound(UNKNOWN));
    }
}
