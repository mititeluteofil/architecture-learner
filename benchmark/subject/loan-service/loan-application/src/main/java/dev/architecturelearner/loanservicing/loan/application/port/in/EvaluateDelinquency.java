package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public interface EvaluateDelinquency {

    record Command(LoanId loanId) {}

    void evaluate(Command command);
}
