package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;

import java.time.LocalDate;
import java.util.Objects;

/** Loan aggregate. Immutable: every command returns a new instance (ADR-0005, ADR-0003, ADR-0006). */
public final class Loan {

    private final LoanId id;
    private final BorrowerId borrower;
    private final Money principal;
    private final Money outstanding;
    private final LoanState state;

    private Loan(LoanId id, BorrowerId borrower, Money principal, Money outstanding, LoanState state) {
        this.id = Objects.requireNonNull(id, "id");
        this.borrower = Objects.requireNonNull(borrower, "borrower");
        this.principal = Objects.requireNonNull(principal, "principal");
        this.outstanding = Objects.requireNonNull(outstanding, "outstanding");
        this.state = Objects.requireNonNull(state, "state");
    }

    public static Loan draft(LoanId id, BorrowerId borrower, Money principal) {
        Objects.requireNonNull(principal, "principal");
        if (!principal.isPositive()) {
            throw new InvalidAmount("Principal must be positive");
        }
        return new Loan(id, borrower, principal, principal, new Draft());
    }

    public Loan activate(LocalDate on) {
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> with(outstanding, new Active(on));
            case Active a -> refuse("ACTIVE");
            case Delinquent d -> refuse("ACTIVE");
            case PaidInFull p -> refuse("ACTIVE");
            case Closed c -> refuse("ACTIVE");
        };
    }

    public Loan applyPayment(Money amount, LocalDate on) {
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> refuse("PAYMENT");
            case Active a -> {
                requireNotBefore(on, a.since());
                Money rest = remainingAfter(amount);
                yield rest.isZero() ? with(rest, new PaidInFull(on)) : with(rest, new Active(a.since()));
            }
            case Delinquent d -> {
                requireNotBefore(on, d.since());
                Money rest = remainingAfter(amount);
                yield rest.isZero() ? with(rest, new PaidInFull(on)) : with(rest, d);
            }
            case PaidInFull p -> refuse("PAYMENT");
            case Closed c -> refuse("PAYMENT");
        };
    }

    public Loan markDelinquent(LocalDate on, int daysPastDue) {
        Objects.requireNonNull(on, "on");
        if (daysPastDue < 1) {
            throw new IllegalArgumentException("daysPastDue must be at least 1");
        }
        return switch (state) {
            case Draft d -> refuse("DELINQUENT");
            case Active a -> {
                requireNotBefore(on, a.since());
                yield with(outstanding, new Delinquent(on, daysPastDue));
            }
            case Delinquent d -> refuse("DELINQUENT");
            case PaidInFull p -> refuse("DELINQUENT");
            case Closed c -> refuse("DELINQUENT");
        };
    }

    public Loan cure(LocalDate on) {
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> refuse("ACTIVE");
            case Active a -> refuse("ACTIVE");
            case Delinquent d -> {
                requireNotBefore(on, d.since());
                yield with(outstanding, new Active(on));
            }
            case PaidInFull p -> refuse("ACTIVE");
            case Closed c -> refuse("ACTIVE");
        };
    }

    public Loan close(LocalDate on) {
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> refuse("CLOSED");
            case Active a -> refuse("CLOSED");
            case Delinquent d -> refuse("CLOSED");
            case PaidInFull p -> {
                requireNotBefore(on, p.on());
                yield with(outstanding, new Closed(on));
            }
            case Closed c -> refuse("CLOSED");
        };
    }

    public LoanId id() {
        return id;
    }

    public BorrowerId borrower() {
        return borrower;
    }

    public Money principal() {
        return principal;
    }

    public Money outstanding() {
        return outstanding;
    }

    public LoanState state() {
        return state;
    }

    private Money remainingAfter(Money payment) {
        if (!payment.isPositive()) {
            throw new InvalidAmount("Payment must be positive");
        }
        if (payment.compareTo(outstanding) > 0) {
            throw new InvalidAmount("Payment " + payment.amount() + " exceeds outstanding " + outstanding.amount());
        }
        return outstanding.minus(payment);
    }

    private Loan with(Money newOutstanding, LoanState newState) {
        return new Loan(id, borrower, principal, newOutstanding, newState);
    }

    private Loan refuse(String to) {
        throw new IllegalTransition(stateName(), to);
    }

    private String stateName() {
        return switch (state) {
            case Draft d -> "DRAFT";
            case Active a -> "ACTIVE";
            case Delinquent d -> "DELINQUENT";
            case PaidInFull p -> "PAID_IN_FULL";
            case Closed c -> "CLOSED";
        };
    }

    private static void requireNotBefore(LocalDate on, LocalDate since) {
        if (on.isBefore(since)) {
            throw new IllegalArgumentException("Date " + on + " is before " + since);
        }
    }

    @Override
    public boolean equals(Object other) {
        return this == other || (other instanceof Loan loan && id.equals(loan.id));
    }

    @Override
    public int hashCode() {
        return id.hashCode();
    }

    @Override
    public String toString() {
        return "Loan[" + id + ", " + state + "]";
    }
}
