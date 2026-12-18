package dev.architecturelearner.loanservicing.payments.domain.model;

/** Why the loan refused a payment (ADR-0023). */
public enum RejectionReason { LOAN_CLOSED, CURRENCY_MISMATCH, NOT_FOUND }
