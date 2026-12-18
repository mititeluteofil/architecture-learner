package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;

import java.time.Clock;
import java.time.LocalDate;

public final class ActivateLoanService implements ActivateLoan {

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;
    private final Clock clock;

    public ActivateLoanService(LoanRepository repository, LoanEventPublisher publisher, Clock clock) {
        this.repository = repository;
        this.publisher = publisher;
        this.clock = clock;
    }

    @Override
    public Loan execute(Command command) {
        Loan loan = LoanLookup.load(repository, command.loanId());
        loan.activate(LocalDate.now(clock));
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return loan;
    }
}
