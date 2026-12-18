package dev.architecturelearner.loanservicing.loan.domain.model;

import java.util.Objects;
import java.util.UUID;

public record BorrowerId(UUID value) {

    public BorrowerId {
        Objects.requireNonNull(value, "value");
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
