package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.time.LocalDate;

public record LoanCured(LoanId loanId, LocalDate on) implements LoanEvent {
}
