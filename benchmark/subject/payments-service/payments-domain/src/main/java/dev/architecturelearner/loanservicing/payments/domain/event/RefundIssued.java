package dev.architecturelearner.loanservicing.payments.domain.event;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;

import java.time.LocalDate;

/** The refund step finished: the money was sent back. */
public record RefundIssued(PaymentId paymentId, LoanId loanId, RefundId refundId, Money amount, RefundCause cause,
                           LocalDate on) implements PaymentEvent {}
