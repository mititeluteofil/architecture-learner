package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

public final class HandleLoanEventService implements HandleLoanEvent {

    private static final Logger LOG = LoggerFactory.getLogger(HandleLoanEventService.class);

    private final Inbox inbox;
    private final LoanViews views;

    public HandleLoanEventService(Inbox inbox, LoanViews views) {
        this.inbox = inbox;
        this.views = views;
    }

    @Override
    public void handle(Command command) {
        if (!inbox.firstTime(command.messageId())) {
            return;
        }
        if (!views.upsert(command.loanId(), command.currency(), command.state())) {
            LOG.info("Loan {} is not in loan_view yet (its LoanOriginated was not seen); {} not cached",
                    command.loanId(), command.state());
        }
    }
}
