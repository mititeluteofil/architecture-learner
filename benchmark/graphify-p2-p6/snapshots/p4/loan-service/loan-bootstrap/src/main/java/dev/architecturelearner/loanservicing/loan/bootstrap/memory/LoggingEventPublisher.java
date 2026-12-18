package dev.architecturelearner.loanservicing.loan.bootstrap.memory;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.util.List;

/** Logs events; the outbox and the broker arrive in P5. */
public final class LoggingEventPublisher implements LoanEventPublisher {

    private static final Logger LOG = LoggerFactory.getLogger(LoggingEventPublisher.class);

    @Override
    public void publish(List<LoanEvent> events) {
        events.forEach(event -> LOG.info("Loan event: {}", event));
    }
}
