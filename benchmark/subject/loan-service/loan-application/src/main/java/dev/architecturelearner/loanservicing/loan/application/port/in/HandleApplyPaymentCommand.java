package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;

import java.util.UUID;

/**
 * Handles the {@code ApplyPaymentToLoan} command that payments-service sends (ADR-0023): dedupe on the inbox, apply
 * the payment, then reply with an applied or a rejected message. A repeated {@code commandId} does nothing.
 * Loan-service stays unaware of sagas: {@code sagaId} is only echoed back in the reply.
 */
public interface HandleApplyPaymentCommand {

    void handle(Command command);

    record Command(UUID commandId, UUID sagaId, PaymentId paymentId, LoanId loanId, Money amount) {}
}
