package dev.architecturelearner.loanservicing.loan.application.port.out;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;

import java.util.UUID;

/**
 * Sends replies to payments-service through the transactional outbox (ADR-0020), in the caller's transaction, so a
 * reply is sent if and only if the work it reports was committed.
 */
public interface LoanReplyPublisher {

    void publish(LoanReply reply);

    sealed interface LoanReply {
        UUID sagaId();

        UUID commandId();

        PaymentId paymentId();

        LoanId loanId();
    }

    record PaymentAppliedToLoan(UUID sagaId, UUID commandId, PaymentId paymentId, LoanId loanId, Money applied,
                                Money excess) implements LoanReply {}

    record PaymentRejectedByLoan(UUID sagaId, UUID commandId, PaymentId paymentId, LoanId loanId, Reason reason)
            implements LoanReply {}

    /** The reasons ADR-0023 allows. */
    enum Reason { LOAN_CLOSED, CURRENCY_MISMATCH, NOT_FOUND }
}
