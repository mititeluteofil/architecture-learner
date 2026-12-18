package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;

public record Closed(LocalDate on) implements LoanState {}
