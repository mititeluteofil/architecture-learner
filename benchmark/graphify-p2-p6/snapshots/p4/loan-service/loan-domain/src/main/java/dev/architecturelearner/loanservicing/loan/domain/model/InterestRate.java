package dev.architecturelearner.loanservicing.loan.domain.model;

import java.math.BigDecimal;
import java.math.MathContext;
import java.util.Objects;

/** Nominal annual interest rate in percent, 0 to 100 inclusive. */
public record InterestRate(BigDecimal annualPercent) {

    private static final BigDecimal MAX = BigDecimal.valueOf(100);
    private static final BigDecimal MONTHS_TIMES_100 = BigDecimal.valueOf(1200);

    public InterestRate {
        Objects.requireNonNull(annualPercent, "annualPercent");
        if (annualPercent.signum() < 0 || annualPercent.compareTo(MAX) > 0) {
            throw new IllegalArgumentException("Interest rate must be between 0 and 100 but was " + annualPercent);
        }
    }

    public static InterestRate ofPercent(String percent) {
        return new InterestRate(new BigDecimal(percent));
    }

    /** Monthly rate as a fraction (12% a year is 0.01). */
    public BigDecimal monthly(MathContext mc) {
        return annualPercent.divide(MONTHS_TIMES_100, mc);
    }
}
