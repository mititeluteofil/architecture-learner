package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;

import java.util.Objects;

public final class GetLoanService implements GetLoan {

    private final LoanRepository repository;

    public GetLoanService(LoanRepository repository) {
        this.repository = Objects.requireNonNull(repository, "repository");
    }

    @Override
    public Loan handle(Command command) {
        return repository.findById(command.loanId())
                .orElseThrow(() -> new LoanNotFound(command.loanId().value()));
    }
}
