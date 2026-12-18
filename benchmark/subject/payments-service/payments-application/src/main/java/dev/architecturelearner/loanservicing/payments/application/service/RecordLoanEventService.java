package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.RecordLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViewRepository;

public final class RecordLoanEventService implements RecordLoanEvent {

    private final LoanViewRepository views;

    public RecordLoanEventService(LoanViewRepository views) {
        this.views = views;
    }

    @Override
    public void record(Notice notice) {
        views.upsert(notice.loanId(), notice.currency(), notice.state(), notice.at());
    }
}
