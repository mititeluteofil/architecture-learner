package dev.architecturelearner.loanservicing.loan.domain.model;

import java.time.LocalDate;
import java.util.Objects;

/** One scheduled repayment: what is due and what has been paid so far, split in principal and interest. */
public record Installment(int number, LocalDate dueDate, Money principalDue, Money interestDue,
                          Money principalPaid, Money interestPaid) {

    public Installment {
        if (number < 1) {
            throw new IllegalArgumentException("Installment number must be at least 1 but was " + number);
        }
        Objects.requireNonNull(dueDate, "dueDate");
        Objects.requireNonNull(principalDue, "principalDue");
        Objects.requireNonNull(interestDue, "interestDue");
        Objects.requireNonNull(principalPaid, "principalPaid");
        Objects.requireNonNull(interestPaid, "interestPaid");
        // compareTo rejects any other currency with CurrencyMismatch
        requireWithin(principalPaid, principalDue, "principal");
        requireWithin(interestPaid, interestDue, "interest");
        if (principalDue.isNegative() || interestDue.isNegative()) {
            throw new IllegalArgumentException("Amounts due must not be negative");
        }
    }

    public static Installment due(int number, LocalDate dueDate, Money principalDue, Money interestDue) {
        Money zero = Money.zero(principalDue.currency());
        return new Installment(number, dueDate, principalDue, interestDue, zero, zero);
    }

    public boolean isSettled() {
        return principalPaid.compareTo(principalDue) == 0 && interestPaid.compareTo(interestDue) == 0;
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

    private static void requireWithin(Money paid, Money due, String what) {
        if (paid.isNegative() || paid.compareTo(due) > 0) {
            throw new IllegalArgumentException("Invalid " + what + " amounts: " + paid + " against " + due);
        }
    }
}
