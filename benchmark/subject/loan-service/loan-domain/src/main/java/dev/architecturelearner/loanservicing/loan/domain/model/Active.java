package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

public record Active(LocalDate since) implements LoanState {
    public Active {
        Objects.requireNonNull(since, "since");
    }
}
