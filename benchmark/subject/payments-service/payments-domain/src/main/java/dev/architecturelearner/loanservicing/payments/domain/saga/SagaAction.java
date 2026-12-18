package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.util.UUID;

/** What the application layer must do after a transition; the saga itself touches nothing outside memory. */
public sealed interface SagaAction {

    /** Write {@code ApplyPaymentToLoan} to the outbox; a resend carries the same {@code commandId}. */
    record SendApplyPaymentCommand(UUID commandId, int attempt) implements SagaAction {
    }

    /** Record a refund of {@code amount} for the {@code RefundWorker} to issue. */
    record RequestRefund(UUID refundId, Money amount) implements SagaAction {
    }

    record PublishPaymentCompleted(Money applied, Money refunded) implements SagaAction {
    }

    record PublishPaymentRefunded(Money refunded, RejectionReason reason) implements SagaAction {
    }

    record RaiseFailureAlert(String cause) implements SagaAction {
    }
}
