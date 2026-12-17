package dev.architecturelearner.loanservicing.loan.domain.service;

/** A loan is delinquent once its oldest unsettled installment is at least {@code thresholdDays} past due. */
public record DelinquencyPolicy(int thresholdDays) {

    public static final int DEFAULT_THRESHOLD_DAYS = 30;

    public DelinquencyPolicy {
        if (thresholdDays < 1) {
            throw new IllegalArgumentException("thresholdDays must be at least 1");
        }
    }

    public static DelinquencyPolicy standard() {
        return new DelinquencyPolicy(DEFAULT_THRESHOLD_DAYS);
    }

    /** Inclusive: exactly {@code thresholdDays} past due is delinquent. */
    public boolean isDelinquent(int daysPastDue) {
        return daysPastDue >= thresholdDays;
    }
}
