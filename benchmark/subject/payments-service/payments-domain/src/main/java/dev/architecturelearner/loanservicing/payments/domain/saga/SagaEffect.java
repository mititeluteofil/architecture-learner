package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

/** What the application must do for a transition. The saga decides; it does no I/O (ADR-0023). */
public sealed interface SagaEffect {

    /** Send {@code ApplyPaymentToLoan}, with the same {@code commandId} every time. */
    record SendApplyCommand() implements SagaEffect {}

    record RecordApplication(Money applied, Money excess) implements SagaEffect {}

    record RecordRejection(RejectionReason reason) implements SagaEffect {}

    /** Create the refund and publish {@code RefundRequested}. */
    record RequestRefund(RefundReason reason) implements SagaEffect {}

    record PublishCompleted() implements SagaEffect {}

    record PublishRefunded() implements SagaEffect {}

    /** The saga gave up at {@code step}. */
    record RaiseAlert(Step step, String reason) implements SagaEffect {}

    /** The input does not apply in this state (a duplicate or late reply): nothing changes, but it is logged. */
    record Ignored(String reason) implements SagaEffect {}
}
