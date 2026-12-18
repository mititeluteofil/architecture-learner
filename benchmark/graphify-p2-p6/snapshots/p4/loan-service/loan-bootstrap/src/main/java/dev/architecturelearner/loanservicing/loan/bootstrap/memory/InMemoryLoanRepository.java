package dev.architecturelearner.loanservicing.loan.bootstrap.memory;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

import java.util.Optional;
import java.util.concurrent.ConcurrentHashMap;

/** Thread-safe; stores and returns copies, so callers never share a mutable aggregate. Replaced by JDBC in P5. */
public final class InMemoryLoanRepository implements LoanRepository {

    private final ConcurrentHashMap<LoanId, Loan> stored = new ConcurrentHashMap<>();

    @Override
    public Optional<Loan> findById(LoanId id) {
        return Optional.ofNullable(stored.get(id)).map(InMemoryLoanRepository::copy);
    }

    @Override
    public void save(Loan loan) {
        stored.put(loan.id(), copy(loan));
    }

    private static Loan copy(Loan loan) {
        return Loan.restore(loan.id(), loan.borrower(), loan.principal(), loan.rate(), loan.term(),
                loan.schedule(), loan.state(), loan.version());
    }
}
