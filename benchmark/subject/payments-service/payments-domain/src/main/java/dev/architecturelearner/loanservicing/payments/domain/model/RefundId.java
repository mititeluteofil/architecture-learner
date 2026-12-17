package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;
import java.util.UUID;

/** A refund; its id is derived from the saga id, so a retry never issues a second refund. */
public record RefundId(UUID value) {
    public RefundId {
        Objects.requireNonNull(value, "value");
    }

    public static RefundId newId() {
        return new RefundId(UUID.randomUUID());
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
