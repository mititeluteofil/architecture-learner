package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

public record Closed(LocalDate on) implements LoanState {
    public Closed {
        Objects.requireNonNull(on, "on");
    }
}
