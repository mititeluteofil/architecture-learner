package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public interface EvaluateDelinquency {

    Loan handle(Command command);

    record Command(LoanId loanId) {
    }
}
