package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;

public record Delinquent(LocalDate since, int daysPastDue) implements LoanState {}
