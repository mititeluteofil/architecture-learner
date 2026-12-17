package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;

/** Raises the alert for a saga that gave up. */
public interface SagaAlerts {

    void sagaFailed(SagaId sagaId, PaymentId paymentId, String reason);
}
