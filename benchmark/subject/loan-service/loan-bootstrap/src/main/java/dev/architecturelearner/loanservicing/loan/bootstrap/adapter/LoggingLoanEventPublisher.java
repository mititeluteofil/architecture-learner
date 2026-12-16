package dev.architecturelearner.loanservicing.loan.bootstrap.adapter;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.util.List;

/** Logs events; real publishing arrives with the outbox in P5. */
public final class LoggingLoanEventPublisher implements LoanEventPublisher {

    private static final Logger log = LoggerFactory.getLogger(LoggingLoanEventPublisher.class);

    @Override
    public void publish(List<LoanEvent> events) {
        events.forEach(event -> log.info("Loan event: {}", event));
    }
}
