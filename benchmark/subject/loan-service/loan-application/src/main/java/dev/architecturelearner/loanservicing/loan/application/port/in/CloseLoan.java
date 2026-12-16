package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public interface CloseLoan {

    record Command(LoanId loanId) {}

    void close(Command command);
}
