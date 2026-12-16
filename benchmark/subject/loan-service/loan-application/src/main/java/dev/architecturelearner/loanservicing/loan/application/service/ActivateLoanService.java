package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;

import java.time.Clock;
import java.time.LocalDate;

public final class ActivateLoanService implements ActivateLoan {

    private final LoanRepository loans;
    private final LoanEventPublisher publisher;
    private final Clock clock;

    public ActivateLoanService(LoanRepository loans, LoanEventPublisher publisher, Clock clock) {
        this.loans = loans;
        this.publisher = publisher;
        this.clock = clock;
    }

    @Override
    public void activate(Command command) {
        Loan loan = loans.findById(command.loanId()).orElseThrow(() -> new LoanNotFound(command.loanId().toString()));
        loan.activate(LocalDate.now(clock));
        loans.save(loan);
        publisher.publish(loan.pullEvents());
    }
}
