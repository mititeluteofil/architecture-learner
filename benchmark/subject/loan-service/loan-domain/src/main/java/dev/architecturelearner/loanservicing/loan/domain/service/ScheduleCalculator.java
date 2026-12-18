package dev.architecturelearner.loanservicing.loan.domain.service;

import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.RepaymentSchedule;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.math.BigDecimal;
import java.math.MathContext;
import java.math.RoundingMode;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;
import java.util.Objects;

/** Annuity schedule maths: HALF_EVEN to the currency decimals; the last installment absorbs the rounding remainder. */
public final class ScheduleCalculator {

    private static final MathContext MC = MathContext.DECIMAL128;
    private static final BigDecimal MONTHS_PERCENT = BigDecimal.valueOf(1200);

    private ScheduleCalculator() {}

    public static RepaymentSchedule annuity(Money principal, InterestRate rate, Term term, LocalDate firstDue) {
        Objects.requireNonNull(principal, "principal");
        Objects.requireNonNull(rate, "rate");
        Objects.requireNonNull(term, "term");
        Objects.requireNonNull(firstDue, "firstDue");
        BigDecimal monthlyRate = rate.annualPercent().divide(MONTHS_PERCENT, MC);
        Money payment = payment(principal, monthlyRate, term.months());

        List<Installment> installments = new ArrayList<>(term.months());
        Money balance = principal;
        for (int n = 1; n <= term.months(); n++) {
            Money interest = balance.times(monthlyRate, RoundingMode.HALF_EVEN);
            Money principalDue;
            if (n == term.months()) {
                principalDue = balance;
            } else {
                principalDue = payment.minus(interest);
                if (!principalDue.isPositive()) {
                    principalDue = Money.zero(principal.currency());
                } else if (principalDue.amount().compareTo(balance.amount()) > 0) {
                    principalDue = balance;
                }
            }
            installments.add(Installment.due(n, firstDue.plusMonths(n - 1L), principalDue, interest));
            balance = balance.minus(principalDue);
        }
        return new RepaymentSchedule(installments);
    }

    private static Money payment(Money principal, BigDecimal monthlyRate, int months) {
        BigDecimal raw;
        if (monthlyRate.signum() == 0) {
            raw = principal.amount().divide(BigDecimal.valueOf(months), MC);
        } else {
            BigDecimal growth = BigDecimal.ONE.add(monthlyRate).pow(months, MC);
            raw = principal.amount().multiply(monthlyRate, MC).multiply(growth, MC)
                .divide(growth.subtract(BigDecimal.ONE), MC);
        }
        int digits = principal.currency().getDefaultFractionDigits();
        return new Money(raw.setScale(digits, RoundingMode.HALF_EVEN), principal.currency());
    }
}
