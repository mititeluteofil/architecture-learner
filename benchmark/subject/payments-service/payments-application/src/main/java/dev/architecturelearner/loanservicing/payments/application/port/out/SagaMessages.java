package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;

import java.time.LocalDate;

/** Everything payments-service sends: the command to loan-service and its own events. Reliable via the outbox. */
public interface SagaMessages {

    /** The command's message id is the command id, so a resend is deduplicated by loan-service's inbox. */
    record ApplyPaymentToLoan(SagaId sagaId, CommandId commandId, PaymentId paymentId, LoanId loanId, Money amount,
                              LocalDate receivedOn) {}

    void sendApplyPayment(ApplyPaymentToLoan command);

    void publish(PaymentEvent event);
}
