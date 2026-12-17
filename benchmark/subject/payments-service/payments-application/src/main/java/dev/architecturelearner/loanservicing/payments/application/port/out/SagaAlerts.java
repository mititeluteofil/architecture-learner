package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.UUID;

/** Tells operators a saga needs a person (ADR-0023); the adapter turns it into a metric. */
public interface SagaAlerts {

    void sagaFailed(UUID sagaId, UUID paymentId, String cause);
}
