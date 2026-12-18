package dev.architecturelearner.loanservicing.loan.application.port.out;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;

import java.util.List;

public interface LoanEventPublisher {

    void publish(List<LoanEvent> events);
}
