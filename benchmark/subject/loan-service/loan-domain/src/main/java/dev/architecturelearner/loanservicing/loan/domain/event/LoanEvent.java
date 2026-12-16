package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

/** Something that happened to a loan (ADR-0011). Recorded by the aggregate, pulled by the application. */
public sealed interface LoanEvent
        permits LoanOriginated, LoanActivated, PaymentApplied, LoanDelinquent, LoanCured, LoanPaidInFull, LoanClosed {

    LoanId loanId();
}
