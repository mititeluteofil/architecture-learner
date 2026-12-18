package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;

import java.time.Clock;
import java.time.LocalDate;
import java.util.Objects;

public final class ActivateLoanService implements ActivateLoan {

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;
    private final Clock clock;

    public ActivateLoanService(LoanRepository repository, LoanEventPublisher publisher, Clock clock) {
        this.repository = Objects.requireNonNull(repository, "repository");
        this.publisher = Objects.requireNonNull(publisher, "publisher");
        this.clock = Objects.requireNonNull(clock, "clock");
    }

    @Override
    public Loan handle(Command command) {
        Loan loan = repository.findById(command.loanId())
                .orElseThrow(() -> new LoanNotFound(command.loanId().value()));
        loan.activate(LocalDate.now(clock));
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return loan;
    }
}
