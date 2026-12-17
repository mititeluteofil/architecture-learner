package dev.architecturelearner.loanservicing.loan.bootstrap.contract;

import dev.architecturelearner.loanservicing.loan.bootstrap.LoanServiceApplication;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.stubrunner.StubTrigger;
import org.springframework.cloud.contract.stubrunner.spring.AutoConfigureStubRunner;
import org.springframework.cloud.contract.stubrunner.spring.StubRunnerProperties.StubsMode;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Duration;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.awaitility.Awaitility.await;

/**
 * loan-service is the consumer of payments-service's command (ADR-0025): the Stub Runner sends the command from the
 * contract to {@code loan.commands.v1}, and the real {@code @KafkaListener} handles it. The loan in the contract does
 * not exist, so the reply is a rejection.
 */
@SpringBootTest(classes = {LoanServiceApplication.class, ContractMessagingConfiguration.class},
        webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
@AutoConfigureStubRunner(ids = "dev.architecturelearner.loanservicing:loan-bootstrap:+:stubs",
        stubsMode = StubsMode.CLASSPATH)
class ApplyPaymentCommandStubTest {

    private static final UUID COMMAND = UUID.fromString("0190a1b2-0000-7000-8000-0000000000e1");

    @Autowired
    StubTrigger trigger;
    @Autowired
    JdbcClient jdbc;

    @BeforeEach
    void theCommandIsNew() {
        jdbc.sql("DELETE FROM inbox WHERE message_id = :id").param("id", COMMAND).update();
        jdbc.sql("DELETE FROM outbox WHERE topic = 'loan.replies.v1' AND payload ->> 'commandId' = :id")
                .param("id", COMMAND.toString()).update();
    }

    @Test
    void theCommandFromTheContractIsAnsweredWithARejectionOnTheReplyTopic() {
        trigger.trigger("applyPaymentToLoan");

        await().atMost(Duration.ofSeconds(20)).untilAsserted(() -> {
            var replies = jdbc.sql("""
                            SELECT event_type, payload ->> 'reason' AS reason FROM outbox
                             WHERE topic = 'loan.replies.v1' AND payload ->> 'commandId' = :id""")
                    .param("id", COMMAND.toString())
                    .query((rs, row) -> rs.getString("event_type") + ":" + rs.getString("reason")).list();
            assertThat(replies).containsExactly("loan.PaymentRejectedByLoan.v1:NOT_FOUND");
        });
    }
}
