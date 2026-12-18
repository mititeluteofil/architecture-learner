package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.service.ScheduleCalculator;

import java.time.LocalDate;
import java.util.List;
import java.util.Optional;

public record RepaymentSchedule(List<Installment> installments) {

    public RepaymentSchedule {
        installments = List.copyOf(installments);
        if (installments.isEmpty()) {
            throw new IllegalArgumentException("A schedule needs at least one installment");
        }
    }

    public static RepaymentSchedule annuity(Money principal, InterestRate rate, Term term, LocalDate firstDue) {
        return ScheduleCalculator.annuity(principal, rate, term, firstDue);
    }

    public Money outstandingPrincipal() {
        Money total = Money.zero(installments.get(0).principalDue().currency());
        for (Installment i : installments) {
            total = total.plus(i.principalOutstanding());
        }
        return total;
    }

    public Optional<Installment> oldestUnsettled() {
        return installments.stream().filter(i -> !i.isSettled()).findFirst();
    }
}
