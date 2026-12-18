package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;

public record PaidInFull(LocalDate on) implements LoanState {}
