package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.application.port.in.HandleApplyPaymentCommand;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.test.annotation.DirtiesContext;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;

import java.time.Duration;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.doThrow;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;

/**
 * A failure that may pass (ADR-0024: {@code ConcurrentModification}, transient database errors) is retried with
 * backoff, five attempts in all, and only then dead-lettered.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "loan.messaging.enabled=true", "loan.messaging.retry.initial-interval=PT0.05S",
        "loan.messaging.retry.max-interval=PT0.2S", "loan.messaging.retry.attempts=5"})
class LoanCommandsListenerRetryTest {

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KafkaSupport::bootstrapServers);
    }

    @MockBean HandleApplyPaymentCommand handler;

    @Test
    void aRetryableFailureIsTriedFiveTimesThenDeadLettered() {
        LoanId loan = LoanId.newId();
        doThrow(new ConcurrentModification(loan)).when(handler).handle(any());
        String message = CommandMessages.applyPayment(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(),
                UUID.randomUUID(), loan.toString(), "100.00", "EUR");
        KafkaSupport.send("loan.commands.v1", loan.toString(), message);

        List<ConsumerRecord<String, String>> dead = KafkaSupport.consume("loan.commands.v1.dlt",
                records -> records.stream().anyMatch(r -> r.value().equals(message)), Duration.ofSeconds(60));

        assertThat(dead).anyMatch(r -> r.value().equals(message));
        verify(handler, times(5)).handle(any());
    }
}
