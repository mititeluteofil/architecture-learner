package dev.architecturelearner.loanservicing.system.contract;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.system.SystemTestEnvironment;
import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.stubrunner.StubTrigger;
import org.springframework.cloud.contract.stubrunner.spring.AutoConfigureStubRunner;
import org.springframework.cloud.contract.stubrunner.spring.StubRunnerProperties;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.awaitility.Awaitility.await;

/**
 * Consumer side of payments-service's command contract (contracts/scc/payments-messaging): Stub Runner plays
 * payments-service and triggers {@code ApplyPaymentToLoan} onto a real {@code loan.commands.v1}; the real
 * loan-service consumes it. The loan in the stub has a fixed id, so that loan is created first.
 */
@SpringBootTest(classes = KafkaStubConfiguration.class, webEnvironment = SpringBootTest.WebEnvironment.NONE)
@AutoConfigureStubRunner(ids = "dev.architecturelearner.loanservicing:payments-adapter-messaging",
    stubsMode = StubRunnerProperties.StubsMode.CLASSPATH)
class LoanConsumesPaymentsCommandContractTest {

    private static final UUID LOAN = UUID.fromString("0192f3a0-0000-7000-8000-000000000001");
    private static final UUID COMMAND = UUID.fromString("22222222-2222-4222-8222-222222222222");
    private static final JdbcClient DB = SystemTestEnvironment.admin();
    private static ConfigurableApplicationContext loan;

    @Autowired
    StubTrigger trigger;

    @BeforeAll
    static void startLoanWithTheStubsLoan() {
        loan = SystemTestEnvironment.startLoanService();
        Loan stubsLoan = Loan.originate(new LoanId(LOAN), new BorrowerId(UUID.randomUUID()),
            new Money(new BigDecimal("1000"), Currency.getInstance("EUR")), new InterestRate(new BigDecimal("6")),
            new Term(12), LocalDate.now().plusMonths(1));
        stubsLoan.activate(LocalDate.now());
        loan.getBean(TransactionTemplate.class).executeWithoutResult(
            status -> loan.getBean(LoanRepository.class).save(stubsLoan));
    }

    @AfterAll
    static void stopLoan() {
        loan.close();
    }

    private static long repliesFor(String type) {
        return DB.sql("SELECT count(*) FROM loan.outbox WHERE event_type = ? AND payload->>'commandId' = ?")
            .param(type).param(COMMAND.toString()).query(Long.class).single();
    }

    @Test
    void theCommandIsAppliedOnceAndAnsweredEvenWhenItIsDeliveredAgain() {
        trigger.trigger("applyPaymentToLoan");

        await().atMost(Duration.ofSeconds(60)).untilAsserted(() ->
            assertThat(repliesFor("loan.PaymentAppliedToLoan.v1")).isEqualTo(1));
        assertThat(DB.sql("SELECT payload->'applied'->>'amount' FROM loan.outbox WHERE event_type = "
                + "'loan.PaymentAppliedToLoan.v1' AND payload->>'commandId' = ?")
            .param(COMMAND.toString()).query(String.class).single()).isEqualTo("150");
        assertThat(DB.sql("SELECT payload->>'sagaId' FROM loan.outbox WHERE event_type = "
                + "'loan.PaymentAppliedToLoan.v1' AND payload->>'commandId' = ?")
            .param(COMMAND.toString()).query(String.class).single()).isEqualTo("11111111-1111-4111-8111-111111111111");
        assertThat(DB.sql("SELECT count(*) FROM loan.inbox WHERE message_id = ?").param(COMMAND)
            .query(Long.class).single()).isEqualTo(1);

        // payments-service resends commands with the same id; the second copy must change nothing.
        trigger.trigger("applyPaymentToLoan");

        await().during(Duration.ofSeconds(3)).atMost(Duration.ofSeconds(15)).untilAsserted(() -> {
            assertThat(repliesFor("loan.PaymentAppliedToLoan.v1")).isEqualTo(1);
            assertThat(DB.sql("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentApplied.v1' "
                + "AND aggregate_id = ?").param(LOAN).query(Long.class).single()).isEqualTo(1);
        });
    }
}
