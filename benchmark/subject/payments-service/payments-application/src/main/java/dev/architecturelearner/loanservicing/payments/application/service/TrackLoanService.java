package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.TrackLoan;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;

import java.util.Objects;
import java.util.UUID;

public final class TrackLoanService implements TrackLoan {

    private final Inbox inbox;
    private final LoanViews views;

    public TrackLoanService(Inbox inbox, LoanViews views) {
        this.inbox = Objects.requireNonNull(inbox, "inbox");
        this.views = Objects.requireNonNull(views, "views");
    }

    @Override
    public void handle(UUID messageId, LoanChange change) {
        if (!inbox.firstDelivery(messageId)) {
            return;
        }
        views.upsert(change.loanId(), change.state(), change.currency());
    }
}
