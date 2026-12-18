package dev.architecturelearner.loanservicing.loan.application.testing;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.util.HashMap;
import java.util.Map;
import java.util.Optional;

public final class InMemoryLoanRepository implements LoanRepository {

    private final Map<LoanId, Loan> loans = new HashMap<>();
    private RuntimeException failOnSave;

    @Override
    public Optional<Loan> findById(LoanId id) {
        return Optional.ofNullable(loans.get(id));
    }

    @Override
    public void save(Loan loan) {
        if (failOnSave != null) {
            throw failOnSave;
        }
        loans.put(loan.id(), loan);
    }

    /** Makes every later {@code save} throw, to test that nothing is published after a failed save. */
    public void failOnSave(RuntimeException error) {
        this.failOnSave = error;
    }

    public int size() {
        return loans.size();
    }
}
