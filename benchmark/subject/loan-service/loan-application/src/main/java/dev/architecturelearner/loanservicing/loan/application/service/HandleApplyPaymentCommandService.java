package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.HandleApplyPaymentCommand;
import dev.architecturelearner.loanservicing.loan.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher.PaymentAppliedToLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher.PaymentRejectedByLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher.Reason;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;

/**
 * Inbox, then apply, then reply (ADR-0024). It must run in <em>one</em> transaction with {@code applyPayment} being
 * the plain service: if the use case were its own transactional bean, the {@link DomainException} of a refused
 * payment would mark the shared transaction rollback-only and the rejection reply would be lost with it.
 * A {@code ConcurrentModification} is not caught: it rolls back the inbox row too, and the listener retries.
 */
public final class HandleApplyPaymentCommandService implements HandleApplyPaymentCommand {

    private final Inbox inbox;
    private final ApplyPayment applyPayment;
    private final LoanReplyPublisher replies;

    public HandleApplyPaymentCommandService(Inbox inbox, ApplyPayment applyPayment, LoanReplyPublisher replies) {
        this.inbox = inbox;
        this.applyPayment = applyPayment;
        this.replies = replies;
    }

    @Override
    public void handle(Command command) {
        if (!inbox.firstTime(command.commandId())) {
            return;
        }
        try {
            PaymentApplication result = applyPayment.execute(
                    new ApplyPayment.Command(command.loanId(), command.paymentId(), command.amount()));
            replies.publish(new PaymentAppliedToLoan(command.sagaId(), command.commandId(), command.paymentId(),
                    command.loanId(), result.applied(), result.excess()));
        } catch (DomainException refused) {
            replies.publish(new PaymentRejectedByLoan(command.sagaId(), command.commandId(), command.paymentId(),
                    command.loanId(), reason(refused)));
        }
    }

    /**
     * ADR-0023 allows three reasons. A draft or paid-in-full loan takes no payments, which is closest to
     * {@code LOAN_CLOSED}; an amount the loan's currency cannot hold is closest to {@code CURRENCY_MISMATCH}.
     */
    private static Reason reason(DomainException e) {
        return switch (e) {
            case LoanNotFound x -> Reason.NOT_FOUND;
            case CurrencyMismatch x -> Reason.CURRENCY_MISMATCH;
            case InvalidAmount x -> Reason.CURRENCY_MISMATCH;
            case IllegalTransition x -> Reason.LOAN_CLOSED;
        };
    }
}
