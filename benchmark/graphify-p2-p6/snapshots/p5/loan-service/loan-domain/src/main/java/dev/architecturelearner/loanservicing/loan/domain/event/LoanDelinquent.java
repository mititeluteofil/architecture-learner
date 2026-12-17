package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.time.LocalDate;

public record LoanDelinquent(LoanId loanId, LocalDate on, int daysPastDue) implements LoanEvent {}
