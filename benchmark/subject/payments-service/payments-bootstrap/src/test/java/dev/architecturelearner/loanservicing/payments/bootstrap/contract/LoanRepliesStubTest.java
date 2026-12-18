package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.bootstrap.PaymentsServiceApplication;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.stubrunner.StubTrigger;
import org.springframework.cloud.contract.stubrunner.spring.AutoConfigureStubRunner;
import org.springframework.cloud.contract.stubrunner.spring.StubRunnerProperties.StubsMode;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

import java.math.BigDecimal;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.awaitility.Awaitility.await;

/**
 * payments-service is the consumer of loan-service's replies (ADR-0025): the Stub Runner sends the replies from the
 * contracts to {@code loan.replies.v1}, and the real {@code @KafkaListener} and saga react to them.
 */
@SpringBootTest(classes = {PaymentsServiceApplication.class, ContractMessagingConfiguration.class},
        properties = "spring.config.name=" + PaymentsServiceApplication.CONFIG_NAME)
@AutoConfigureStubRunner(ids = "dev.architecturelearner.loanservicing:payments-bootstrap:+:stubs",
        stubsMode = StubsMode.CLASSPATH)
class LoanRepliesStubTest {

    private static final UUID PAYMENT = UUID.fromString("0190a1b2-0000-7000-8000-0000000000b1");
    private static final UUID SAGA = UUID.fromString("0190a1b2-0000-7000-8000-0000000000e2");
    private static final UUID COMMAND = UUID.fromString("0190a1b2-0000-7000-8000-0000000000e1");
    private static final UUID LOAN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1");
    private static final Currency EUR = Currency.getInstance("EUR");

    @Autowired
    StubTrigger trigger;
    @Autowired
    GetPayment getPayment;
    @Autowired
    PaymentRepository payments;
    @Autowired
    SagaRepository sagas;
    @Autowired
    JdbcClient jdbc;
    @Autowired
    PlatformTransactionManager transactions;

    @BeforeEach
    void aPaymentWaitingForTheLoan() {
        jdbc.sql("DELETE FROM payments.refunds WHERE payment_id = :id").param("id", PAYMENT).update();
        jdbc.sql("DELETE FROM payments.payment_sagas WHERE payment_id = :id").param("id", PAYMENT).update();
        jdbc.sql("DELETE FROM payments.payments WHERE id = :id").param("id", PAYMENT).update();
        jdbc.sql("DELETE FROM payments.inbox WHERE message_id IN (:ids)").param("ids", java.util.List.of(
                UUID.fromString("0190a1b2-0000-7000-8000-0000000000d2"),
                UUID.fromString("0190a1b2-0000-7000-8000-0000000000d3"))).update();
        Money amount = new Money(new BigDecimal("100.00"), EUR);
        new TransactionTemplate(transactions).executeWithoutResult(status -> {
            payments.save(new Payment(new PaymentId(PAYMENT), LOAN, amount, LocalDate.parse("2026-03-01")));
            sagas.save(PaymentAllocationSaga.reconstitute(SAGA, PAYMENT, LOAN, amount,
                    new SagaState.AwaitingLoan(COMMAND, 1, Instant.now().plusSeconds(3600)), 0));
        });
    }

    private String statusOfThePayment() {
        return getPayment.handle(new GetPayment.Query(PAYMENT)).state().stateName();
    }

    @Test
    void anAppliedReplyCompletesTheSaga() {
        trigger.trigger("paymentAppliedToLoan");

        await().atMost(java.time.Duration.ofSeconds(20)).untilAsserted(() ->
                assertThat(statusOfThePayment()).isEqualTo("COMPLETED"));
    }

    @Test
    void aRejectedReplyMovesTheSagaToRefund() {
        trigger.trigger("paymentRejectedByLoan");

        await().atMost(java.time.Duration.ofSeconds(20)).untilAsserted(() ->
                assertThat(statusOfThePayment()).isIn("REFUND_PENDING", "REFUNDED"));
    }
}
