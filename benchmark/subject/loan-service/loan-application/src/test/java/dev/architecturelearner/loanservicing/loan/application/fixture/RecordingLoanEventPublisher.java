package dev.architecturelearner.loanservicing.loan.application.fixture;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;

import java.util.ArrayList;
import java.util.List;

public final class RecordingLoanEventPublisher implements LoanEventPublisher {

    private final List<LoanEvent> published = new ArrayList<>();

    @Override
    public void publish(List<LoanEvent> events) {
        published.addAll(events);
    }

    public List<LoanEvent> published() {
        return List.copyOf(published);
    }
}
