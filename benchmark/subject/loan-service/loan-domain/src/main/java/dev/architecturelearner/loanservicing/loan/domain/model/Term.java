package dev.architecturelearner.loanservicing.loan.domain.model;

/** Loan term in months, 1 to 360. */
public record Term(int months) {

    public Term {
        if (months < 1 || months > 360) {
            throw new IllegalArgumentException("Term must be between 1 and 360 months, got " + months);
        }
    }
}
