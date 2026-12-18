package dev.architecturelearner.loanservicing.loan.domain.service;

import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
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
import java.util.Currency;
import java.util.List;
import java.util.Objects;

/** Pure annuity maths: monthly, HALF_EVEN at the currency's minor unit, last installment absorbs the remainder. */
public final class ScheduleCalculator {

    private static final MathContext MC = MathContext.DECIMAL128;
    private static final RoundingMode ROUNDING = RoundingMode.HALF_EVEN;

    private ScheduleCalculator() {}

    public static RepaymentSchedule annuity(Money principal, InterestRate rate, Term term, LocalDate firstDue) {
        Objects.requireNonNull(principal, "principal");
        Objects.requireNonNull(rate, "rate");
        Objects.requireNonNull(term, "term");
        Objects.requireNonNull(firstDue, "firstDue");
        if (!principal.isPositive()) {
            throw new InvalidAmount("Principal must be positive");
        }
        Currency currency = principal.currency();
        int digits = Math.max(currency.getDefaultFractionDigits(), 0);
        int n = term.months();
        BigDecimal monthly = rate.monthly(MC);

        BigDecimal level;
        if (monthly.signum() == 0) {
            level = principal.amount().divide(BigDecimal.valueOf(n), MC);
        } else {
            BigDecimal growth = BigDecimal.ONE.add(monthly).pow(n, MC);
            level = principal.amount().multiply(monthly).multiply(growth)
                    .divide(growth.subtract(BigDecimal.ONE), MC);
        }
        level = level.setScale(digits, ROUNDING);

        List<Installment> installments = new ArrayList<>(n);
        Money balance = principal;
        for (int k = 1; k <= n; k++) {
            Money interest = balance.times(monthly, ROUNDING);
            Money principalPart;
            if (k == n) {
                principalPart = balance;
            } else {
                BigDecimal part = level.subtract(interest.amount()).max(BigDecimal.ZERO);
                principalPart = new Money(part, currency);
                if (principalPart.compareTo(balance) > 0) {
                    principalPart = balance;
                }
            }
            // plusMonths on the first due date (not the previous one) keeps month-end days: 31 Jan, 28 Feb, 31 Mar.
            installments.add(Installment.scheduled(k, firstDue.plusMonths(k - 1L), principalPart, interest));
            balance = balance.minus(principalPart);
        }
        return new RepaymentSchedule(installments);
    }
}
