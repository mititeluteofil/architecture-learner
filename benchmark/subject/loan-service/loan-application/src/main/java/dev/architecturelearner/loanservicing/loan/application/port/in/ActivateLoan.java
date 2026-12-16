package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public interface ActivateLoan {

    record Command(LoanId loanId) {}

    void activate(Command command);
}
