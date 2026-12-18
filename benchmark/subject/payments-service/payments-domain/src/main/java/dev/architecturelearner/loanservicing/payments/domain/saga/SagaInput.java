package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

/** What can happen to a saga. Replies are matched to the saga's command before they get here. */
public sealed interface SagaInput {

    record Start() implements SagaInput {}

    record LoanApplied(Money applied, Money excess) implements SagaInput {}

    record LoanRejected(RejectionReason reason) implements SagaInput {}

    /** No reply within the deadline. */
    record Timeout() implements SagaInput {}

    record RefundSucceeded() implements SagaInput {}

    record RefundFailed() implements SagaInput {}

    /** Internal: settles {@link SagaState.Applied}. */
    record Settle() implements SagaInput {}
}
