package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

public record PaidInFull(LocalDate on) implements LoanState {
    public PaidInFull {
        Objects.requireNonNull(on, "on");
    }
}
