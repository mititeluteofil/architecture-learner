package dev.architecturelearner.loanservicing.payments.domain.event;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.time.LocalDate;

/** The loan refused the payment and all of it went back. */
public record PaymentRefunded(PaymentId paymentId, LoanId loanId, Money refunded, RejectionReason reason,
                              LocalDate on) implements PaymentEvent {}
