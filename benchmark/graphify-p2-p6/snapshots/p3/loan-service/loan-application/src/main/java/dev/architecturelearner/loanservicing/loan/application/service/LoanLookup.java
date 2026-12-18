package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

/** Shared by the services: load a loan or fail with {@link LoanNotFound}. */
final class LoanLookup {

    private LoanLookup() {}

    static Loan load(LoanRepository repository, LoanId id) {
        return repository.findById(id).orElseThrow(() -> new LoanNotFound("Loan " + id + " not found"));
    }
}
