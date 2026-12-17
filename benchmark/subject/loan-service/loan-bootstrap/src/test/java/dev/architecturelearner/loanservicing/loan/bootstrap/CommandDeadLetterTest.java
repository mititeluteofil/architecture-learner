package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.bootstrap.contract.ContractMessagingConfiguration;
import dev.architecturelearner.loanservicing.loan.bootstrap.contract.KafkaContractMessaging;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.kafka.core.KafkaTemplate;

import java.util.concurrent.TimeUnit;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0024: a command that can never be handled is not retried for ever; it lands on {@code loan.commands.v1.dlt}. */
@SpringBootTest(classes = {LoanServiceApplication.class, ContractMessagingConfiguration.class},
        webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class CommandDeadLetterTest {

    @Autowired
    KafkaTemplate<String, String> kafka;
    @Autowired
    KafkaContractMessaging topics;
    @Autowired
    JdbcClient jdbc;

    @Test
    void aMalformedCommandIsDeadLetteredWithoutAReplyOrAnInboxRow() throws Exception {
        topics.mark("loan.commands.v1.dlt");
        long repliesBefore = jdbc.sql("SELECT count(*) FROM outbox WHERE topic = 'loan.replies.v1'")
                .query(Long.class).single();
        long inboxBefore = jdbc.sql("SELECT count(*) FROM inbox").query(Long.class).single();

        kafka.send("loan.commands.v1", "poison-key", "this is not a command").get(10, TimeUnit.SECONDS);

        var dead = topics.receive("loan.commands.v1.dlt", 30, TimeUnit.SECONDS, null);
        assertThat(dead).isNotNull();
        assertThat(dead.getPayload()).isEqualTo("this is not a command");
        assertThat(jdbc.sql("SELECT count(*) FROM outbox WHERE topic = 'loan.replies.v1'").query(Long.class).single())
                .isEqualTo(repliesBefore);
        assertThat(jdbc.sql("SELECT count(*) FROM inbox").query(Long.class).single()).isEqualTo(inboxBefore);
    }
}
