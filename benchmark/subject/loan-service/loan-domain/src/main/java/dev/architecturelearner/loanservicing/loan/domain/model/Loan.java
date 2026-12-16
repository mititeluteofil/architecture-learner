package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;

import java.time.LocalDate;
import java.util.Objects;

/**
 * Loan aggregate: immutable, equal by id only (ADR-0005). Every command is one exhaustive
 * {@code switch} over {@link LoanState} with no {@code default} branch (ADR-0006), following
 * the ADR-0003 table plus cure (Delinquent to Active).
 */
public final class Loan {

    private final LoanId id;
    private final BorrowerId borrower;
    private final Money principal;
    private final Money outstanding;
    private final LoanState state;

    private Loan(LoanId id, BorrowerId borrower, Money principal, Money outstanding, LoanState state) {
        this.id = id;
        this.borrower = borrower;
        this.principal = principal;
        this.outstanding = outstanding;
        this.state = state;
    }

    public static Loan draft(LoanId id, BorrowerId borrower, Money principal) {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(borrower, "borrower");
        Objects.requireNonNull(principal, "principal");
        if (!principal.isPositive()) {
            throw new InvalidAmount("Principal must be positive but was " + principal);
        }
        return new Loan(id, borrower, principal, principal, new Draft());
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

    public Loan activate(LocalDate on) {
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> withState(new Active(on));
            case Active a -> throw illegal("Active");
            case Delinquent d -> throw illegal("Active");
            case PaidInFull p -> throw illegal("Active");
            case Closed c -> throw illegal("Active");
        };
    }

    public Loan applyPayment(Money amount, LocalDate on) {
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(on, "on");
        if (!amount.isPositive()) {
            throw new InvalidAmount("Payment must be positive but was " + amount);
        }
        return switch (state) {
            case Draft d -> throw illegal("PaidInFull");
            case Active a -> {
                requireNotBefore(on, a.since());
                yield reduceBalance(amount, on);
            }
            case Delinquent d -> {
                requireNotBefore(on, d.since());
                yield reduceBalance(amount, on);
            }
            case PaidInFull p -> throw illegal("PaidInFull");
            case Closed c -> throw illegal("PaidInFull");
        };
    }

    public Loan markDelinquent(LocalDate on, int daysPastDue) {
        Objects.requireNonNull(on, "on");
        if (daysPastDue < 1) {
            throw new IllegalArgumentException("daysPastDue must be at least 1 but was " + daysPastDue);
        }
        return switch (state) {
            case Draft d -> throw illegal("Delinquent");
            case Active a -> {
                requireNotBefore(on, a.since());
                yield withState(new Delinquent(on, daysPastDue));
            }
            case Delinquent d -> throw illegal("Delinquent");
            case PaidInFull p -> throw illegal("Delinquent");
            case Closed c -> throw illegal("Delinquent");
        };
    }

    public Loan cure(LocalDate on) {
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> throw illegal("Active");
            case Active a -> throw illegal("Active");
            case Delinquent d -> {
                requireNotBefore(on, d.since());
                yield withState(new Active(on));
            }
            case PaidInFull p -> throw illegal("Active");
            case Closed c -> throw illegal("Active");
        };
    }

    public Loan close(LocalDate on) {
        Objects.requireNonNull(on, "on");
        return switch (state) {
            case Draft d -> throw illegal("Closed");
            case Active a -> throw illegal("Closed");
            case Delinquent d -> throw illegal("Closed");
            case PaidInFull p -> {
                requireNotBefore(on, p.on());
                yield withState(new Closed(on));
            }
            case Closed c -> throw illegal("Closed");
        };
    }

    private Loan reduceBalance(Money amount, LocalDate on) {
        if (amount.compareTo(outstanding) > 0) { // also rejects a different currency
            throw new InvalidAmount("Payment " + amount + " exceeds outstanding " + outstanding);
        }
        Money remaining = outstanding.minus(amount);
        LoanState next = remaining.isZero() ? new PaidInFull(on) : state;
        return new Loan(id, borrower, principal, remaining, next);
    }

    private Loan withState(LoanState next) {
        return new Loan(id, borrower, principal, outstanding, next);
    }

    private IllegalTransition illegal(String to) {
        return new IllegalTransition(state.stateName(), to);
    }

    private static void requireNotBefore(LocalDate on, LocalDate since) {
        if (on.isBefore(since)) {
            throw new IllegalArgumentException("Date " + on + " is before the current state's date " + since);
        }
    }

    @Override
    public boolean equals(Object o) {
        return this == o || (o instanceof Loan other && id.equals(other.id));
    }

    @Override
    public int hashCode() {
        return id.hashCode();
    }

    @Override
    public String toString() {
        return "Loan[" + id + ", " + state.stateName() + ", outstanding=" + outstanding + "]";
    }
}
