package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;

import java.time.Clock;
import java.time.LocalDate;
import java.util.Objects;

public final class EvaluateDelinquencyService implements EvaluateDelinquency {

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;
    private final Clock clock;
    private final DelinquencyPolicy policy;

    public EvaluateDelinquencyService(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                                      DelinquencyPolicy policy) {
        this.repository = Objects.requireNonNull(repository, "repository");
        this.publisher = Objects.requireNonNull(publisher, "publisher");
        this.clock = Objects.requireNonNull(clock, "clock");
        this.policy = Objects.requireNonNull(policy, "policy");
    }

    @Override
    public Loan handle(Command command) {
        Loan loan = repository.findById(command.loanId())
                .orElseThrow(() -> new LoanNotFound(command.loanId().value()));
        loan.evaluateDelinquency(LocalDate.now(clock), policy);
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return loan;
    }
}
