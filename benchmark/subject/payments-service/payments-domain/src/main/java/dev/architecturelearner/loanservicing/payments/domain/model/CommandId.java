package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;
import java.util.UUID;

/** Identifies the ApplyPaymentToLoan command; a resend keeps it, so loan-service can deduplicate. */
public record CommandId(UUID value) {
    public CommandId {
        Objects.requireNonNull(value, "value");
    }

    public static CommandId newId() {
        return new CommandId(UUID.randomUUID());
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
