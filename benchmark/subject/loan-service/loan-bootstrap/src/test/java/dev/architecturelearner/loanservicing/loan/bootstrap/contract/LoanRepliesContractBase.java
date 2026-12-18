package dev.architecturelearner.loanservicing.loan.bootstrap.contract;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.HandleApplyPaymentCommand;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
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
 * Base class of the generated producer tests for {@code contracts/scc/loan-service/messaging} (ADR-0025):
 * loan-service is the producer of {@code loan.replies.v1}. Each trigger delivers a command to the real handler; the
 * reply goes through the database, the outbox and the relay to {@link CapturingMessaging}, where the generated
 * test receives it.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.NONE, properties = {
        "loan.messaging.enabled=true", "loan.outbox.relay.interval=PT0.1S",
        "spring.kafka.admin.auto-create=false", "spring.kafka.listener.auto-startup=false"})
@Import(ContractMessagingConfiguration.class)
public abstract class LoanRepliesContractBase {

    private static final Currency EUR = Currency.getInstance("EUR");

    @Autowired OriginateLoan originateLoan;
    @Autowired ActivateLoan activateLoan;
    @Autowired HandleApplyPaymentCommand handler;
    @Autowired CapturingMessaging messaging;

    @BeforeEach
    void forgetEarlierMessages() {
        messaging.clear();
    }

    private LoanId newLoan(boolean activate) {
        var loan = originateLoan.execute(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()),
                new Money(new BigDecimal("1000.00"), EUR), new InterestRate(new BigDecimal("12")), new Term(3),
                LocalDate.now().plusMonths(1)));
        if (activate) {
            activateLoan.execute(new ActivateLoan.Command(loan.id()));
        }
        return loan.id();
    }

    private void command(LoanId loan, String amount) {
        handler.handle(new HandleApplyPaymentCommand.Command(UUID.randomUUID(), UUID.randomUUID(), PaymentId.newId(),
                loan, new Money(new BigDecimal(amount), EUR)));
    }

    /** Trigger of {@code payment_applied_to_loan.groovy}: more than the loan can take, so there is an excess. */
    public void paymentIsAppliedWithExcess() {
        command(newLoan(true), "5000.00");
    }

    /** Trigger of {@code payment_rejected_by_loan.groovy}: a draft loan takes no payments (LOAN_CLOSED). */
    public void paymentIsRejected() {
        command(newLoan(false), "100.00");
    }
}
