package dev.architecturelearner.loanservicing.loan.application.port.out;

import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.util.Optional;

public interface LoanRepository {

    Optional<Loan> findById(LoanId id);

    void save(Loan loan);
}
