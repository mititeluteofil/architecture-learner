package dev.architecturelearner.loanservicing.payments.domain.error;

/** The saga changed since it was read (optimistic lock); retry. */
public final class SagaConcurrentModification extends DomainException {
    public SagaConcurrentModification(String sagaId, long expectedVersion) {
        super("concurrent-modification", "Saga " + sagaId + " was modified concurrently (expected version "
            + expectedVersion + ")");
    }
}
