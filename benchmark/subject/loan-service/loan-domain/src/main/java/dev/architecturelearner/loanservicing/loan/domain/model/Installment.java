package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

/** One scheduled repayment. Immutable; paying returns a new instance. */
public record Installment(int number, LocalDate dueDate, Money principalDue, Money interestDue,
                          Money principalPaid, Money interestPaid) {

    public Installment {
        Objects.requireNonNull(dueDate, "dueDate");
        Objects.requireNonNull(principalDue, "principalDue");
        Objects.requireNonNull(interestDue, "interestDue");
        Objects.requireNonNull(principalPaid, "principalPaid");
        Objects.requireNonNull(interestPaid, "interestPaid");
        if (number < 1) {
            throw new IllegalArgumentException("Installment number must be at least 1");
        }
        if (principalPaid.compareTo(principalDue) > 0 || interestPaid.compareTo(interestDue) > 0) {
            throw new IllegalArgumentException("Installment " + number + " is paid beyond what is due");
        }
    }

    public static Installment scheduled(int number, LocalDate dueDate, Money principalDue, Money interestDue) {
        Money zero = Money.zero(principalDue.currency());
        return new Installment(number, dueDate, principalDue, interestDue, zero, zero);
    }

    public boolean isSettled() {
        return principalPaid.compareTo(principalDue) >= 0 && interestPaid.compareTo(interestDue) >= 0;
    }

    public Money principalOutstanding() {
        return principalDue.minus(principalPaid);
    }

    public Money interestOutstanding() {
        return interestDue.minus(interestPaid);
    }

    public Installment pay(Money interest, Money principal) {
        return new Installment(number, dueDate, principalDue, interestDue,
                principalPaid.plus(principal), interestPaid.plus(interest));
    }
}
