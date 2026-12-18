package dev.architecturelearner.loanservicing.loan.domain.model;

public sealed interface LoanState permits Draft, Active, Delinquent, PaidInFull, Closed {}
