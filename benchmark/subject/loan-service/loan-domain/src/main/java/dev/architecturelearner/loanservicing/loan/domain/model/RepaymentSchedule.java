package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.service.ScheduleCalculator;

import java.time.LocalDate;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.Optional;

/** Ordered installments of a loan, oldest first. Immutable; payments produce a new schedule. */
public record RepaymentSchedule(List<Installment> installments) {

    public RepaymentSchedule {
        installments = List.copyOf(installments);
        if (installments.isEmpty()) {
            throw new IllegalArgumentException("A schedule needs at least one installment");
        }
        Currency currency = installments.get(0).principalDue().currency();
        for (Installment i : installments) {
            if (!i.principalDue().currency().equals(currency)) {
                throw new CurrencyMismatch(currency, i.principalDue().currency());
            }
        }
    }

    public static RepaymentSchedule annuity(Money principal, InterestRate rate, Term term, LocalDate firstDue) {
        return new RepaymentSchedule(ScheduleCalculator.annuity(principal, rate, term, firstDue));
    }

    public Money outstandingPrincipal() {
        Money total = Money.zero(currency());
        for (Installment i : installments) {
            total = total.plus(i.principalOutstanding());
        }
        return total;
    }

    public Optional<Installment> oldestUnsettled() {
        return installments.stream().filter(i -> !i.isSettled()).findFirst();
    }

    /** Days between the oldest unsettled installment's due date and {@code today}; 0 if none is overdue. */
    public int daysPastDue(LocalDate today) {
        return oldestUnsettled()
                .map(i -> (int) Math.max(0, ChronoUnit.DAYS.between(i.dueDate(), today)))
                .orElse(0);
    }

    public Currency currency() {
        return installments.get(0).principalDue().currency();
    }

    /** Result of {@link #allocate}: the new schedule, what went where, and what was left over. */
    record Allocated(RepaymentSchedule schedule, List<InstallmentAllocation> lines, Money excess) {
    }

    /** ADR-0026 waterfall: oldest unsettled installment first, interest then principal. Pure. */
    Allocated allocate(Money amount) {
        if (!amount.currency().equals(currency())) {
            throw new CurrencyMismatch(currency(), amount.currency());
        }
        Money remaining = amount;
        List<Installment> updated = new ArrayList<>();
        List<InstallmentAllocation> lines = new ArrayList<>();
        for (Installment i : installments) {
            if (remaining.isZero() || i.isSettled()) {
                updated.add(i);
                continue;
            }
            Money interest = min(remaining, i.interestOutstanding());
            remaining = remaining.minus(interest);
            Money principal = min(remaining, i.principalOutstanding());
            remaining = remaining.minus(principal);
            updated.add(i.withPayment(interest, principal));
            if (!interest.isZero() || !principal.isZero()) {
                lines.add(new InstallmentAllocation(i.number(), interest, principal));
            }
        }
        return new Allocated(new RepaymentSchedule(updated), lines, remaining);
    }

    private static Money min(Money a, Money b) {
        return a.compareTo(b) <= 0 ? a : b;
    }
}
