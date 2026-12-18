package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.util.UUID;

/** What can happen to a saga. Replies carry the {@code commandId} they answer; a stale one is ignored. */
public sealed interface SagaInput {

    /** The payment was stored; send the command. */
    record Start(UUID commandId) implements SagaInput {
    }

    /** The loan applied {@code applied} of the payment; {@code excess} is the rest. */
    record LoanApplied(UUID commandId, Money applied, Money excess) implements SagaInput {
    }

    record LoanRejected(UUID commandId, RejectionReason reason) implements SagaInput {
    }

    /** The refund gateway accepted refund {@code refundId}. */
    record RefundIssued(UUID refundId) implements SagaInput {
    }

    /** The sweeper found the saga past its deadline. */
    record TimedOut() implements SagaInput {
    }
}
