package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;

import java.time.LocalDate;

public record PaymentApplied(LoanId loanId, PaymentId paymentId, Money applied, Money excess, LocalDate on)
        implements LoanEvent {
}
