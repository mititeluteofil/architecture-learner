package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;

import java.time.Clock;
import java.time.LocalDate;

/** Evaluates one loan per command: the repository has no "find all" (ADR-0010). */
public final class EvaluateDelinquencyService implements EvaluateDelinquency {

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;
    private final Clock clock;
    private final DelinquencyPolicy policy;

    public EvaluateDelinquencyService(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                                      DelinquencyPolicy policy) {
        this.repository = repository;
        this.publisher = publisher;
        this.clock = clock;
        this.policy = policy;
    }

    @Override
    public Loan execute(Command command) {
        Loan loan = LoanLookup.load(repository, command.loanId());
        loan.evaluateDelinquency(LocalDate.now(clock), policy);
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return loan;
    }
}
