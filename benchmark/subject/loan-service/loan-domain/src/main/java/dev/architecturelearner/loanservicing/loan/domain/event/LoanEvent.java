package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public sealed interface LoanEvent
    permits LoanOriginated, LoanActivated, PaymentApplied, LoanDelinquent, LoanCured, LoanPaidInFull, LoanClosed {

    LoanId loanId();
}
