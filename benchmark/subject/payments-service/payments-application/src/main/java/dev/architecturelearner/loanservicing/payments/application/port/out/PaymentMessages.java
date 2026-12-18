package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.util.UUID;

/** Everything payments-service says to others. Each call writes an outbox row in the caller's transaction (ADR-0020). */
public interface PaymentMessages {

    /** The command for {@code loan.commands.v1}; a resend has the same {@code commandId}. */
    void applyPaymentToLoan(UUID sagaId, UUID commandId, Payment payment);

    void paymentCompleted(Payment payment, Money applied, Money refunded);

    void paymentRefunded(Payment payment, Money refunded, RejectionReason reason);

    void refundIssued(UUID refundId, Payment payment, Money amount);
}
