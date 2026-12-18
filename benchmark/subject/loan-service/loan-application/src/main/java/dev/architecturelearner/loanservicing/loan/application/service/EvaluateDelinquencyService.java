package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;

import java.time.Clock;
import java.time.LocalDate;

public final class EvaluateDelinquencyService implements EvaluateDelinquency {

    private final LoanRepository loans;
    private final LoanEventPublisher publisher;
    private final Clock clock;
    private final DelinquencyPolicy policy;

    public EvaluateDelinquencyService(LoanRepository loans, LoanEventPublisher publisher, Clock clock,
                                      DelinquencyPolicy policy) {
        this.loans = loans;
        this.publisher = publisher;
        this.clock = clock;
        this.policy = policy;
    }

    @Override
    public void evaluate(Command command) {
        Loan loan = loans.findById(command.loanId()).orElseThrow(() -> new LoanNotFound(command.loanId().toString()));
        loan.evaluateDelinquency(LocalDate.now(clock), policy);
        loans.save(loan);
        publisher.publish(loan.pullEvents());
    }
}
