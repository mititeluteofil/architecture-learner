package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;

import java.time.LocalDate;
import java.util.Objects;

/**
 * Loan aggregate (ADR-0005): identity-based equality, immutable; every command returns a new instance.
 * Transitions follow ADR-0003 (plus cure) as one exhaustive switch over LoanState (ADR-0006).
 */
public final class Loan {

    private final LoanId id;
    private final BorrowerId borrower;
    private final Money principal;
    private final Money outstandingBalance;
    private final LoanState state;

    private Loan(LoanId id, BorrowerId borrower, Money principal, Money outstandingBalance, LoanState state) {
        this.id = Objects.requireNonNull(id, "id");
        this.borrower = Objects.requireNonNull(borrower, "borrower");
        this.principal = Objects.requireNonNull(principal, "principal");
        this.outstandingBalance = Objects.requireNonNull(outstandingBalance, "outstandingBalance");
        this.state = Objects.requireNonNull(state, "state");
    }

    public static Loan draft(LoanId id, BorrowerId borrower, Money principal) {
        Objects.requireNonNull(principal, "principal");
        if (!principal.isPositive()) {
            throw new InvalidAmount("Principal must be positive");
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

    public Money outstandingBalance() {
        return outstandingBalance;
    }

    public LoanState state() {
        return state;
    }

    public Loan activate(LocalDate on) {
        return switch (state) {
            case Draft d -> withState(new Active(on));
            case Active a -> refuse("Active");
            case Delinquent d -> refuse("Active");
            case PaidInFull p -> refuse("Active");
            case Closed c -> refuse("Active");
        };
    }

    public Loan markDelinquent(LocalDate on, int daysPastDue) {
        return switch (state) {
            case Active a -> withState(new Delinquent(on, daysPastDue));
            case Draft d -> refuse("Delinquent");
            case Delinquent x -> refuse("Delinquent");
            case PaidInFull p -> refuse("Delinquent");
            case Closed c -> refuse("Delinquent");
        };
    }

    public Loan cure(LocalDate on) {
        return switch (state) {
            case Delinquent d -> withState(new Active(on));
            case Draft d -> refuse("Active");
            case Active a -> refuse("Active");
            case PaidInFull p -> refuse("Active");
            case Closed c -> refuse("Active");
        };
    }

    public Loan applyPayment(Money amount, LocalDate on) {
        return switch (state) {
            case Active a -> pay(amount, on);
            case Delinquent d -> pay(amount, on);
            case Draft d -> refuse("PaidInFull");
            case PaidInFull p -> refuse("PaidInFull");
            case Closed c -> refuse("PaidInFull");
        };
    }

    public Loan close(LocalDate on) {
        return switch (state) {
            case PaidInFull p -> withState(new Closed(on));
            case Draft d -> refuse("Closed");
            case Active a -> refuse("Closed");
            case Delinquent d -> refuse("Closed");
            case Closed c -> refuse("Closed");
        };
    }

    private Loan pay(Money amount, LocalDate on) {
        Objects.requireNonNull(amount, "amount");
        if (!amount.isPositive()) {
            throw new InvalidAmount("Payment must be positive");
        }
        Money remaining = outstandingBalance.minus(amount);
        if (remaining.amount().signum() < 0) {
            throw new InvalidAmount("Payment exceeds the outstanding balance");
        }
        LoanState next = remaining.amount().signum() == 0 ? new PaidInFull(on) : state;
        return new Loan(id, borrower, principal, remaining, next);
    }

    private Loan withState(LoanState next) {
        return new Loan(id, borrower, principal, outstandingBalance, next);
    }

    private Loan refuse(String to) {
        throw new IllegalTransition(state.getClass().getSimpleName(), to);
    }

    @Override
    public boolean equals(Object o) {
        if (o == this) {
            return true;
        }
        return o != null && o.getClass() == Loan.class && id.equals(((Loan) o).id);
    }

    @Override
    public int hashCode() {
        return id.hashCode();
    }
}
