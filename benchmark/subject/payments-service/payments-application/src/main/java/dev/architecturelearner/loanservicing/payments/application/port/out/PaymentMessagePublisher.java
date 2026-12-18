package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;

import java.time.LocalDate;
import java.util.UUID;

/** Sends commands and events through the transactional outbox, in the caller's transaction (ADR-0020). */
public interface PaymentMessagePublisher {

    void publish(PaymentMessage message);

    sealed interface PaymentMessage {
        LoanId loanId();
    }

    /** Command to loan-service on {@code loan.commands.v1}. A resend repeats {@code commandId}. */
    record ApplyPaymentToLoan(SagaId sagaId, UUID commandId, PaymentId paymentId, LoanId loanId, Money amount,
                              LocalDate receivedOn) implements PaymentMessage {}

    record RefundRequested(RefundId refundId, SagaId sagaId, PaymentId paymentId, LoanId loanId, Money amount,
                           RefundReason reason) implements PaymentMessage {}

    record PaymentCompleted(PaymentId paymentId, SagaId sagaId, LoanId loanId, Money amount, Money applied,
                            Money refunded) implements PaymentMessage {}

    record PaymentRefunded(PaymentId paymentId, SagaId sagaId, LoanId loanId, Money amount, RejectionReason reason)
            implements PaymentMessage {}
}
