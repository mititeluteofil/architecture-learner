package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.bootstrap.PaymentsServiceApplication;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import org.junit.jupiter.api.BeforeEach;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.context.annotation.Import;
import org.springframework.test.annotation.DirtiesContext;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/**
 * Base class of the generated producer tests for {@code contracts/scc/payments-service/messaging} (ADR-0025):
 * payments-service is the producer of {@code loan.commands.v1}. Each trigger runs the real use case; the relay
 * delivers the outbox row to {@link CapturingMessaging}, where the generated test receives it.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.NONE, properties = {
        PaymentsServiceApplication.CONFIG_NAME, "payments.messaging.enabled=true",
        "payments.sagas.scheduling.enabled=false", "payments.outbox.relay.interval=PT0.1S",
        "spring.kafka.admin.auto-create=false", "spring.kafka.listener.auto-startup=false"})
@Import(ContractMessagingConfiguration.class)
public abstract class PaymentsCommandContractBase {

    @Autowired ReceivePayment receivePayment;
    @Autowired CapturingMessaging messaging;

    @BeforeEach
    void forgetEarlierMessages() {
        messaging.clear();
    }

    /** Trigger of {@code apply_payment_to_loan.groovy}: a payment of 400.00 EUR for the contract's loan. */
    public void paymentIsReceived() {
        receivePayment.execute(new ReceivePayment.Command(
                new LoanId(UUID.fromString("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b")),
                new Money(new BigDecimal("400.00"), Currency.getInstance("EUR")), LocalDate.of(2030, 1, 10)));
    }
}
