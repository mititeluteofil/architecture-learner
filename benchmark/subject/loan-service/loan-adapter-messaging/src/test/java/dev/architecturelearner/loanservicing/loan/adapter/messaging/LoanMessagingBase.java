package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessaging;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierObjectMapper;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.transaction.support.TransactionOperations;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

/**
 * Base class of the generated producer tests in contracts/scc/loan-messaging. Each trigger drives the real chain:
 * command listener, outbox, relay, a (recording) Kafka producer. The generated test then checks what was sent.
 */
@SpringBootTest(classes = LoanMessagingBase.Config.class)
public abstract class LoanMessagingBase {

    static final UUID LOAN = UUID.fromString("0192f3a0-0000-7000-8000-000000000001");
    static final UUID SAGA = UUID.fromString("11111111-1111-4111-8111-111111111111");
    static final UUID COMMAND = UUID.fromString("22222222-2222-4222-8222-222222222222");
    static final UUID PAYMENT = UUID.fromString("33333333-3333-4333-8333-333333333333");
    static final Currency EUR = Currency.getInstance("EUR");

    @Configuration(proxyBeanMethods = false)
    static class Config {
        @Bean
        RecordingKafka recordingKafka() {
            return new RecordingKafka();
        }

        @Bean
        ObjectMapper objectMapper() {
            return new ObjectMapper();
        }

        @Bean
        ContractVerifierObjectMapper contractVerifierObjectMapper(ObjectMapper mapper) {
            return new ContractVerifierObjectMapper(mapper);
        }

        @Bean
        ContractVerifierMessaging<ProducerRecord<String, String>> contractVerifierMessaging(RecordingKafka kafka,
                                                                                         ObjectMapper mapper) {
            return RecordedMessageVerifier.messaging(kafka, mapper);
        }
    }

    @Autowired
    RecordingKafka kafka;
    @Autowired
    ObjectMapper mapper;

    private final InMemoryOutbox outbox = new InMemoryOutbox();

    @BeforeEach
    void reset() {
        kafka.sent.clear();
        outbox.rows.clear();
    }

    public void paymentAppliedToLoan() {
        var applied = new PaymentApplication(new PaymentId(PAYMENT), new Money(new BigDecimal("100"), EUR),
            new Money(new BigDecimal("50"), EUR), List.of());
        deliverCommand(command -> applied);
    }

    public void paymentRejectedByLoan() {
        deliverCommand(command -> {
            throw new IllegalTransition("Closed", "Closed");
        });
    }

    private void deliverCommand(dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment applyPayment) {
        Clock clock = Clock.fixed(Instant.parse("2030-01-15T10:00:00Z"), ZoneOffset.UTC);
        var listener = new LoanCommandListener(applyPayment, id -> true,
            (aggregateId, type, payload, headers) -> outbox.add(aggregateId, type, payload, Instant.now()),
            TransactionOperations.withoutTransaction(), mapper, clock);
        listener.handle(new ApplyPaymentToLoanMessage(COMMAND, SAGA, COMMAND, PAYMENT, LOAN.toString(), "150.00",
            "EUR", LocalDate.parse("2030-01-15")));
        new OutboxRelay(outbox, new EventEnvelopeSerializer(mapper), kafka.template, Duration.ofSeconds(5)).poll();
    }
}
