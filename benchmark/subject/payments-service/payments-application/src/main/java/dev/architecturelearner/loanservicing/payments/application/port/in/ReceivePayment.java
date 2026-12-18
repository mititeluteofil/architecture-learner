package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.time.LocalDate;
import java.util.UUID;

/** Stores a payment and starts its allocation saga (ADR-0023); the loan is told over Kafka, not called. */
public interface ReceivePayment {

    GetPayment.PaymentView handle(Command command);

    record Command(UUID loanId, Money amount, LocalDate receivedOn) {
    }
}
