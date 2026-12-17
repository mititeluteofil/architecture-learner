package dev.architecturelearner.loanservicing.payments.domain.event;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;

import java.time.LocalDate;

/** The saga gave up: no reply from loan-service after every resend. Needs a human (an alert is raised). */
public record PaymentFailed(PaymentId paymentId, LoanId loanId, String reason, LocalDate on)
    implements PaymentEvent {}
