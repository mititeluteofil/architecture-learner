package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;

public record Active(LocalDate since) implements LoanState {}
