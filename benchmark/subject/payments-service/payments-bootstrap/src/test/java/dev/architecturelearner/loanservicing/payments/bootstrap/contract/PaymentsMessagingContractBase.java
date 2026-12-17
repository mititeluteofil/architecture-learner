package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import dev.architecturelearner.loanservicing.payments.adapter.messaging.OutboxRelay;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.bootstrap.PaymentsServiceApplication;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.cloud.contract.verifier.messaging.boot.AutoConfigureMessageVerifier;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/**
 * Producer side of the messaging contracts payments-service owns (ADR-0025): the real application, Postgres and Kafka.
 * A trigger runs the real use case and the real outbox relay; the verifier then reads what reached the topic.
 */
@SpringBootTest(classes = {PaymentsServiceApplication.class, ContractMessagingConfiguration.class},
        properties = "spring.config.name=" + PaymentsServiceApplication.CONFIG_NAME)
@AutoConfigureMessageVerifier
public abstract class PaymentsMessagingContractBase {

    @Autowired
    KafkaContractMessaging kafka;
    @Autowired
    ReceivePayment receivePayment;
    @Autowired
    OutboxRelay relay;

    @BeforeEach
    void markTheEndOfTheCommandTopic() {
        kafka.mark("loan.commands.v1");
    }

    /** {@code triggeredBy('paymentReceived()')}: a payment for a loan arrives and its command is published. */
    public void paymentReceived() {
        receivePayment.handle(new ReceivePayment.Command(
                UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1"),
                new Money(new BigDecimal("100.00"), Currency.getInstance("EUR")),
                LocalDate.parse("2026-03-01")));
        relay.poll();
    }
}
