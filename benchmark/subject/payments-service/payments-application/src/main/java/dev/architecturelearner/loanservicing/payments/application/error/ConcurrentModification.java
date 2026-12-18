package dev.architecturelearner.loanservicing.payments.application.error;

import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;

/** The saga was changed by someone else since it was loaded (ADR-0019); the work is retried, not rejected. */
public final class ConcurrentModification extends RuntimeException {

    public ConcurrentModification(SagaId id) {
        super("Saga " + id + " was modified concurrently");
    }
}
