package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.util.UUID;

/**
 * Writes a reply into the outbox, for {@code loan.replies.v1} (ADR-0024: replies are reliable because they go
 * through the outbox). Must be called inside the transaction that handled the command.
 */
public interface ReplyOutbox {

    /** @param type e.g. {@code loan.PaymentAppliedToLoan.v1}; @param dataJson the envelope's {@code data} */
    void append(UUID loanId, String type, String dataJson);
}
