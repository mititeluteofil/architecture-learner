package dev.architecturelearner.loanservicing.payments.domain.model;

/** What a refund compensates: the excess of an overpayment, or the whole payment after a rejection. */
public enum RefundReason { EXCESS, REJECTED }
