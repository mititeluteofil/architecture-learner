package dev.architecturelearner.loanservicing.loan.domain.model;

import java.math.BigDecimal;
import java.util.Objects;

/** Nominal annual interest rate in percent, from 0 to 100 inclusive. */
public record InterestRate(BigDecimal annualPercent) {

    private static final BigDecimal MAX = BigDecimal.valueOf(100);

    public InterestRate {
        Objects.requireNonNull(annualPercent, "annualPercent");
        if (annualPercent.signum() < 0 || annualPercent.compareTo(MAX) > 0) {
            throw new IllegalArgumentException("Interest rate must be between 0 and 100 but was " + annualPercent);
        }
    }
}
