package dev.architecturelearner.loanservicing.loan.bootstrap.adapter;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.util.Map;
import java.util.Optional;
import java.util.concurrent.ConcurrentHashMap;

/** Thread-safe in-memory repository until the JDBC adapter arrives in P5. */
public final class InMemoryLoanRepository implements LoanRepository {

    private final Map<LoanId, Loan> loans = new ConcurrentHashMap<>();

    @Override
    public Optional<Loan> findById(LoanId id) {
        return Optional.ofNullable(loans.get(id));
    }

    @Override
    public void save(Loan loan) {
        loans.put(loan.id(), loan);
    }
}
