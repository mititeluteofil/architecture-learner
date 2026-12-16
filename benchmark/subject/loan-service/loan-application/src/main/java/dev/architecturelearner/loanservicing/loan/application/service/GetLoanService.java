package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;

public final class GetLoanService implements GetLoan {

    private final LoanRepository loans;

    public GetLoanService(LoanRepository loans) {
        this.loans = loans;
    }

    @Override
    public Loan get(Query query) {
        return loans.findById(query.loanId()).orElseThrow(() -> new LoanNotFound(query.loanId().toString()));
    }
}
