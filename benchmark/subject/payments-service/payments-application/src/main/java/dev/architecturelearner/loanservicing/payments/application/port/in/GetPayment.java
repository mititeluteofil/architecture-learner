package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;

import java.time.LocalDate;
import java.util.UUID;

public interface GetPayment {

    /** Throws {@code PaymentNotFound} when there is no such payment. */
    PaymentView handle(Query query);

    record Query(UUID paymentId) {
    }

    /** A payment and where its saga stands. */
    record PaymentView(UUID paymentId, UUID loanId, Money amount, LocalDate receivedOn, SagaState state) {
    }
}
