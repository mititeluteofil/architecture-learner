package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.time.Instant;

/** What can happen to a saga. */
public sealed interface SagaInput {

    /** The payment was stored; send the command. */
    record Start(Instant now) implements SagaInput {}

    /** loan-service's reply PaymentAppliedToLoan. */
    record LoanApplied(CommandId commandId, Money applied, Money excess) implements SagaInput {}

    /** loan-service's reply PaymentRejectedByLoan. */
    record LoanRejected(CommandId commandId, RejectionReason reason) implements SagaInput {}

    /** Internal: the loan took the payment, decide what is left to do. */
    record Settle() implements SagaInput {}

    /** The refund worker sent the money back. */
    record RefundDone() implements SagaInput {}

    /** The sweeper looked at the saga at this time. */
    record TimerFired(Instant now) implements SagaInput {}
}
