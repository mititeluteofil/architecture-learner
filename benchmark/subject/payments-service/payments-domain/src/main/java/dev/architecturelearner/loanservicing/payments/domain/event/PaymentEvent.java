package dev.architecturelearner.loanservicing.payments.domain.event;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;

import java.time.LocalDate;

/** Facts payments-service publishes on payment.events.v1. */
public sealed interface PaymentEvent permits PaymentCompleted, PaymentRefunded, RefundIssued, PaymentFailed {

    PaymentId paymentId();

    LoanId loanId();

    LocalDate on();
}
