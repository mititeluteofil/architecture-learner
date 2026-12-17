package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.util.UUID;

/**
 * Handles a reply on {@code loan.replies.v1}: inbox, then the saga's next step. {@code messageId} is the envelope id
 * (the inbox key); {@code commandId} says which command the loan answers. Duplicates and late replies change nothing.
 */
public interface HandleLoanReply {

    void handle(Reply reply);

    sealed interface Reply {
        UUID messageId();

        UUID sagaId();

        UUID commandId();
    }

    record Applied(UUID messageId, UUID sagaId, UUID commandId, Money applied, Money excess) implements Reply {}

    record Rejected(UUID messageId, UUID sagaId, UUID commandId, RejectionReason reason) implements Reply {}
}
