package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;

/** Raised when a saga gives up (ADR-0023): the adapter logs it and increments the alert metric. */
public interface SagaAlerts {

    void sagaFailed(SagaId saga, PaymentId payment, Step step, String reason);
}
