package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;

/**
 * The states of ADR-0023. Sealed, so {@link PaymentAllocationSaga} is one exhaustive switch.
 * {@link Applied} is a state the saga only passes through: it is settled in the same transition, never stored.
 */
public sealed interface SagaState {

    /** The payment is stored; nothing was sent yet. */
    record Received() implements SagaState {}

    /** The command is out. {@code resends} counts the times it was sent again after a timeout. */
    record AwaitingLoan(int resends) implements SagaState {}

    /** The loan took the payment: {@code applied} of it, and {@code excess} could not be taken. */
    record Applied(Money applied, Money excess) implements SagaState {}

    /** A refund is owed and not yet made. {@code failures} counts refund attempts that failed. */
    record RefundPending(RefundReason reason, int failures) implements SagaState {}

    /** Applied to the loan, any excess refunded. */
    record Completed() implements SagaState {}

    /** The loan refused the payment and all of it was refunded. */
    record Refunded() implements SagaState {}

    /** Out of retries: a person has to look (an alert was raised). {@code at} is the step that failed. */
    record Failed(Step at) implements SagaState {}

    default boolean isFinal() {
        return this instanceof Completed || this instanceof Refunded || this instanceof Failed;
    }
}
