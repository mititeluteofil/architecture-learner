package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.util.UUID;

/** A reply from loan-service on {@code loan.replies.v1}. {@code messageId} is the envelope id, for the inbox. */
public interface HandleLoanReply {

    void handle(UUID messageId, Reply reply);

    sealed interface Reply {
        UUID sagaId();

        UUID commandId();
    }

    record Applied(UUID commandId, UUID sagaId, UUID paymentId, Money applied, Money excess) implements Reply {
    }

    record Rejected(UUID commandId, UUID sagaId, UUID paymentId, RejectionReason reason) implements Reply {
    }
}
