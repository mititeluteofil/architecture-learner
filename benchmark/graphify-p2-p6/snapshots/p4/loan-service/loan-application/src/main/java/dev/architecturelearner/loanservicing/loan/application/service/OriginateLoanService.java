package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public final class OriginateLoanService implements OriginateLoan {

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;

    public OriginateLoanService(LoanRepository repository, LoanEventPublisher publisher) {
        this.repository = repository;
        this.publisher = publisher;
    }

    @Override
    public Loan execute(Command command) {
        Loan loan = Loan.originate(LoanId.newId(), command.borrower(), command.principal(), command.rate(),
                command.term(), command.firstDue());
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return loan;
    }
}
