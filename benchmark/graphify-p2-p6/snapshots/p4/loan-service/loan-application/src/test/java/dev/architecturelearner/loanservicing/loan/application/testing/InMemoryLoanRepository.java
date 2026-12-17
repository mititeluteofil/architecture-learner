package dev.architecturelearner.loanservicing.loan.application.testing;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.util.HashMap;
import java.util.Map;
import java.util.Optional;

/** Stores and returns copies, so a command that forgets to {@code save} is caught by a test. */
public final class InMemoryLoanRepository implements LoanRepository {

    private final Map<LoanId, Loan> stored = new HashMap<>();

    @Override
    public Optional<Loan> findById(LoanId id) {
        return Optional.ofNullable(stored.get(id)).map(InMemoryLoanRepository::copy);
    }

    @Override
    public void save(Loan loan) {
        stored.put(loan.id(), copy(loan));
    }

    public int size() {
        return stored.size();
    }

    private static Loan copy(Loan loan) {
        return Loan.restore(loan.id(), loan.borrower(), loan.principal(), loan.rate(), loan.term(),
                loan.schedule(), loan.state(), loan.version());
    }
}
