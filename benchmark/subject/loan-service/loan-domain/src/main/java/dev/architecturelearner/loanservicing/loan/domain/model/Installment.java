package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

public record Installment(int number, LocalDate dueDate, Money principalDue, Money interestDue,
                          Money principalPaid, Money interestPaid) {

    public Installment {
        Objects.requireNonNull(dueDate, "dueDate");
        Objects.requireNonNull(principalDue, "principalDue");
        Objects.requireNonNull(interestDue, "interestDue");
        Objects.requireNonNull(principalPaid, "principalPaid");
        Objects.requireNonNull(interestPaid, "interestPaid");
    }

    public static Installment due(int number, LocalDate dueDate, Money principalDue, Money interestDue) {
        Money zero = Money.zero(principalDue.currency());
        return new Installment(number, dueDate, principalDue, interestDue, zero, zero);
    }

    public boolean isSettled() {
        return !principalOutstanding().isPositive() && !interestOutstanding().isPositive();
    }

    public Money principalOutstanding() {
        return principalDue.minus(principalPaid);
    }

    public Money interestOutstanding() {
        return interestDue.minus(interestPaid);
    }

    Installment withPayment(Money interest, Money principal) {
        return new Installment(number, dueDate, principalDue, interestDue,
            principalPaid.plus(principal), interestPaid.plus(interest));
    }
}
