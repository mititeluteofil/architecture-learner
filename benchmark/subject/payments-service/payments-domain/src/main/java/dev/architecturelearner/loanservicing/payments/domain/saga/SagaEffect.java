package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

/** What the application layer must do after a transition. The saga itself performs no I/O. */
public sealed interface SagaEffect {

    /** Send (or resend) the ApplyPaymentToLoan command with the saga's command id. */
    record SendCommand() implements SagaEffect {}

    /** Create the refund for the excess, or for the whole payment. */
    record RequestRefund(Money amount, RefundCause cause) implements SagaEffect {}

    /** Publish PaymentCompleted. */
    record PublishCompleted(Money applied, Money refunded) implements SagaEffect {}

    /** Publish PaymentRefunded. */
    record PublishRefunded(Money refunded, RejectionReason reason) implements SagaEffect {}

    /** Raise the alert and publish PaymentFailed. */
    record GiveUp(String reason) implements SagaEffect {}
}
