package dev.architecturelearner.loanservicing.loan.domain.model;

/** Loan lifecycle state with its data (ADR-0003, ADR-0006). */
public sealed interface LoanState permits Draft, Active, Delinquent, PaidInFull, Closed {}
