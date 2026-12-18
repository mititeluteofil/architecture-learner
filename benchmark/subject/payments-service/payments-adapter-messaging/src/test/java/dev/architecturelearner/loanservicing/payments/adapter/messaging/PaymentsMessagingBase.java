package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessaging;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierObjectMapper;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/**
 * Base class of the generated producer tests in contracts/scc/payments-messaging. The trigger drives the real
 * chain: envelope serializer, outbox, relay, a (recording) Kafka producer. The generated test checks what was sent.
 */
@SpringBootTest(classes = PaymentsMessagingBase.Config.class)
public abstract class PaymentsMessagingBase {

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

    public void applyPaymentToLoan() {
        var command = new SagaMessages.ApplyPaymentToLoan(new SagaId(SAGA), new CommandId(COMMAND),
            new PaymentId(PAYMENT), new LoanId(LOAN), new Money(new BigDecimal("150.00"), EUR),
            LocalDate.parse("2030-01-15"));
        Instant now = Instant.parse("2030-01-15T10:00:00Z");
        outbox.add(new PaymentsEnvelopes(mapper).applyPaymentToLoan(command, now), now);

        new OutboxRelay(outbox, kafka.template, Duration.ofSeconds(5)).poll();
    }
}
