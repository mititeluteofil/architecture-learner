package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

public final class OriginateLoanService implements OriginateLoan {

    private final LoanRepository loans;
    private final LoanEventPublisher publisher;

    public OriginateLoanService(LoanRepository loans, LoanEventPublisher publisher) {
        this.loans = loans;
        this.publisher = publisher;
    }

    @Override
    public LoanId originate(Command command) {
        Loan loan = Loan.originate(LoanId.newId(), command.borrower(), command.principal(), command.rate(),
            command.term(), command.firstDue());
        loans.save(loan);
        publisher.publish(loan.pullEvents());
        return loan.id();
    }
}
