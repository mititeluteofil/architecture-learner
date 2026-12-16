package dev.architecturelearner.loanservicing.loan.application.fixture;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.util.HashMap;
import java.util.Map;
import java.util.Optional;

public final class InMemoryLoanRepository implements LoanRepository {

    private final Map<LoanId, Loan> loans = new HashMap<>();

    @Override
    public Optional<Loan> findById(LoanId id) {
        return Optional.ofNullable(loans.get(id));
    }

    @Override
    public void save(Loan loan) {
        loans.put(loan.id(), loan);
    }
}
