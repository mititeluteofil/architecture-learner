package dev.architecturelearner.loanservicing.payments.domain.event;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;

import java.time.LocalDate;

/** The loan took the payment; {@code refunded} is the excess that went back (zero for an exact payment). */
public record PaymentCompleted(PaymentId paymentId, LoanId loanId, Money amount, Money applied, Money refunded,
                               LocalDate on) implements PaymentEvent {}
