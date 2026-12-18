package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.context.ConfigurableApplicationContext;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** "Done when": killing the app between commit and publish loses no event. */
class CrashRecoveryTest {

    /** Arguments, not {@code properties(...)}: those are defaults and the test's application.properties wins. */
    private ConfigurableApplicationContext start(boolean messaging) {
        return new SpringApplicationBuilder(LoanServiceApplication.class)
                .run("--server.port=0", "--loan.messaging.enabled=" + messaging,
                        "--loan.outbox.relay.interval=PT0.1S",
                        "--spring.kafka.bootstrap-servers=" + KafkaSupport.bootstrapServers());
    }

    @Test
    void anEventCommittedBeforeTheAppStoppedIsPublishedAfterTheRestart() {
        String loanId;
        // The first run commits the loan and its event, but its relay never runs: the app "dies" before publishing.
        try (ConfigurableApplicationContext firstRun = start(false)) {
            Loan loan = firstRun.getBean(OriginateLoan.class).execute(new OriginateLoan.Command(
                    new BorrowerId(UUID.randomUUID()), new Money(new BigDecimal("800.00"), Currency.getInstance("EUR")),
                    InterestRate.ofPercent("9"), new Term(4), LocalDate.now().plusMonths(1)));
            loanId = loan.id().toString();
        }

        try (ConfigurableApplicationContext secondRun = start(true)) {
            List<ConsumerRecord<String, String>> received = KafkaSupport.consume(
                    records -> records.stream().anyMatch(r -> loanId.equals(r.key())), Duration.ofSeconds(60));

            List<ConsumerRecord<String, String>> mine = received.stream().filter(r -> loanId.equals(r.key())).toList();
            assertThat(mine).hasSize(1);
            assertThat(KafkaSupport.envelope(mine.get(0)).get("type").asText()).isEqualTo("loan.LoanOriginated.v1");
            assertThat(KafkaSupport.envelope(mine.get(0)).get("subject").asText()).isEqualTo(loanId);
        }
    }
}
