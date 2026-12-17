package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;

import java.time.LocalDate;

/** Receives money for a loan and starts its allocation saga. Replaying an idempotency key returns the same payment. */
public interface ReceivePayment {

    record Command(LoanId loanId, Money amount, LocalDate receivedOn, String idempotencyKey) {}

    PaymentView receive(Command command);
}
