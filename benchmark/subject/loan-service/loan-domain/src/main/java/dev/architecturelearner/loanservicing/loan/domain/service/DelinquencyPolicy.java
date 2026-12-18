package dev.architecturelearner.loanservicing.loan.domain.service;

/** A loan is delinquent once its oldest unsettled installment is at least thresholdDays past due. */
public record DelinquencyPolicy(int thresholdDays) {

    public static final DelinquencyPolicy STANDARD = new DelinquencyPolicy(30);

    public DelinquencyPolicy {
        if (thresholdDays < 1) {
            throw new IllegalArgumentException("Threshold must be at least 1 day, got " + thresholdDays);
        }
    }

    public boolean isDelinquent(long daysPastDue) {
        return daysPastDue >= thresholdDays;
    }
}
