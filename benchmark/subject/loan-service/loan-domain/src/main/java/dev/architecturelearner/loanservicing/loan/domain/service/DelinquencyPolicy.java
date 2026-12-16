package dev.architecturelearner.loanservicing.loan.domain.service;

/** A loan is delinquent once its oldest unpaid installment is at least {@code thresholdDays} overdue. */
public record DelinquencyPolicy(int thresholdDays) {

    public static final int DEFAULT_THRESHOLD_DAYS = 30;

    public DelinquencyPolicy {
        if (thresholdDays < 1) {
            throw new IllegalArgumentException("thresholdDays must be at least 1 but was " + thresholdDays);
        }
    }

    public static DelinquencyPolicy standard() {
        return new DelinquencyPolicy(DEFAULT_THRESHOLD_DAYS);
    }

    public boolean isDelinquent(int daysPastDue) {
        return daysPastDue >= thresholdDays;
    }
}
