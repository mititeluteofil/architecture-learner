package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;

public final class GetLoanService implements GetLoan {

    private final LoanRepository repository;

    public GetLoanService(LoanRepository repository) {
        this.repository = repository;
    }

    @Override
    public Loan execute(Command command) {
        return LoanLookup.load(repository, command.loanId());
    }
}
