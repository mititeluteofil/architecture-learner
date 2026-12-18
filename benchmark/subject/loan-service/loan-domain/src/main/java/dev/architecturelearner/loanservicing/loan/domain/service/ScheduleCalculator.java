package dev.architecturelearner.loanservicing.loan.domain.service;

import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.math.BigDecimal;
import java.math.MathContext;
import java.math.RoundingMode;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;
import java.util.Objects;

/**
 * Monthly annuity schedule (ADR-0009). Payment = principal * q^n / (1 + q + ... + q^(n-1)) with
 * q = 1 + monthly rate, which also holds at 0% without dividing by zero. Amounts round HALF_EVEN;
 * the last installment takes the principal remainder. Due dates count from {@code firstDue}.
 */
public final class ScheduleCalculator {

    private static final MathContext MC = MathContext.DECIMAL128;
    private static final BigDecimal MONTHS_TIMES_PERCENT = BigDecimal.valueOf(1200);

    private ScheduleCalculator() {
    }

    public static List<Installment> annuity(Money principal, InterestRate rate, Term term, LocalDate firstDue) {
        Objects.requireNonNull(principal, "principal");
        Objects.requireNonNull(rate, "rate");
        Objects.requireNonNull(term, "term");
        Objects.requireNonNull(firstDue, "firstDue");

        int n = term.months();
        BigDecimal monthly = rate.annualPercent().divide(MONTHS_TIMES_PERCENT, MC);
        BigDecimal q = BigDecimal.ONE.add(monthly);
        BigDecimal sum = BigDecimal.ZERO;
        BigDecimal power = BigDecimal.ONE;
        for (int k = 0; k < n; k++) {
            sum = sum.add(power);
            power = power.multiply(q, MC);
        }
        Money payment = principal.times(power.divide(sum, MC), RoundingMode.HALF_EVEN);

        List<Installment> installments = new ArrayList<>(n);
        Money balance = principal;
        for (int number = 1; number <= n; number++) {
            Money interest = balance.times(monthly, RoundingMode.HALF_EVEN);
            Money principalPart;
            if (number == n) {
                principalPart = balance;
            } else {
                principalPart = payment.minus(interest);
                if (principalPart.isNegative()) {
                    principalPart = Money.zero(principal.currency());
                } else if (principalPart.compareTo(balance) > 0) {
                    principalPart = balance;
                }
            }
            installments.add(Installment.due(number, firstDue.plusMonths(number - 1L), principalPart, interest));
            balance = balance.minus(principalPart);
        }
        return installments;
    }
}
