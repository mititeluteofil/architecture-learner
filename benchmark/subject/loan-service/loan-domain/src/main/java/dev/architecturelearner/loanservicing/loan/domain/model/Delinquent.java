package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

public record Delinquent(LocalDate since, int daysPastDue) implements LoanState {
    public Delinquent {
        Objects.requireNonNull(since, "since");
        if (daysPastDue < 1) {
            throw new IllegalArgumentException("daysPastDue must be at least 1 but was " + daysPastDue);
        }
    }
}
