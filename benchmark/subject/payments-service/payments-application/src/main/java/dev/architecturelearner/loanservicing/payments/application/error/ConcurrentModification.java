package dev.architecturelearner.loanservicing.payments.application.error;

import java.util.Objects;
import java.util.UUID;

/**
 * The saga was changed by someone else between loading and saving (optimistic lock, as ADR-0019 in loan-service).
 * Not a domain error: a message consumer retries it (ADR-0024).
 */
public final class ConcurrentModification extends RuntimeException {

    public static final String CODE = "concurrent-modification";

    private final UUID sagaId;

    public ConcurrentModification(UUID sagaId) {
        super("Saga " + sagaId + " was modified concurrently; retry");
        this.sagaId = Objects.requireNonNull(sagaId, "sagaId");
    }

    public UUID sagaId() {
        return sagaId;
    }

    public String code() {
        return CODE;
    }
}
