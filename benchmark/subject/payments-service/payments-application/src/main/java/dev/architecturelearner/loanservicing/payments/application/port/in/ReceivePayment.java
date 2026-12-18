package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.time.LocalDate;

/** Accepts a payment and starts its allocation saga; the loan is told asynchronously (ADR-0023). */
public interface ReceivePayment {

    GetPayment.View execute(Command command);

    /** {@code receivedOn} is null for "today". */
    record Command(LoanId loanId, Money amount, LocalDate receivedOn) {}
}
