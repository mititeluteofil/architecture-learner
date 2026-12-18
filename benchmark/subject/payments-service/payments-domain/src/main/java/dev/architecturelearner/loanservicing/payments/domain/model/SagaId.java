package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;
import java.util.UUID;

/** One run of the payment allocation saga. */
public record SagaId(UUID value) {
    public SagaId {
        Objects.requireNonNull(value, "value");
    }

    public static SagaId newId() {
        return new SagaId(UUID.randomUUID());
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
