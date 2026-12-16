package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.time.LocalDate;

public record LoanDelinquent(LoanId loanId, int daysPastDue, LocalDate on) implements LoanEvent {
}
