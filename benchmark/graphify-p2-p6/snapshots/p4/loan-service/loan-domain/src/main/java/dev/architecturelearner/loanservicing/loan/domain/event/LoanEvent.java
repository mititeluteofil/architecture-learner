package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

/** Facts recorded by the {@code Loan} aggregate (ADR-0011). */
public sealed interface LoanEvent
        permits LoanOriginated, LoanActivated, PaymentApplied, LoanDelinquent, LoanCured, LoanPaidInFull, LoanClosed {

    LoanId loanId();
}
