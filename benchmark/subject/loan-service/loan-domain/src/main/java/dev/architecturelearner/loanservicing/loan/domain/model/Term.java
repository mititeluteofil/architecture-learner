package dev.architecturelearner.loanservicing.loan.domain.model;

/** Loan term in months, from 1 to 360 inclusive. */
public record Term(int months) {

    public static final int MAX_MONTHS = 360;

    public Term {
        if (months < 1 || months > MAX_MONTHS) {
            throw new IllegalArgumentException("Term must be between 1 and " + MAX_MONTHS + " months but was " + months);
        }
    }
}
