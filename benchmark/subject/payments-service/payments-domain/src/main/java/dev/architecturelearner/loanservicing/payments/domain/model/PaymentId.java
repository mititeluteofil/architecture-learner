package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;
import java.util.UUID;

/** A payment received by payments-service. */
public record PaymentId(UUID value) {
    public PaymentId {
        Objects.requireNonNull(value, "value");
    }

    public static PaymentId newId() {
        return new PaymentId(UUID.randomUUID());
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
