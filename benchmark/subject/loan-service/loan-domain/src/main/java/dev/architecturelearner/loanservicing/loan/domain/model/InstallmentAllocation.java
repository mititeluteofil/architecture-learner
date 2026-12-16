package dev.architecturelearner.loanservicing.loan.domain.model;

import java.util.Objects;

/** What one payment settled on one installment. */
public record InstallmentAllocation(int installmentNumber, Money interest, Money principal) {

    public InstallmentAllocation {
        Objects.requireNonNull(interest, "interest");
        Objects.requireNonNull(principal, "principal");
    }
}
