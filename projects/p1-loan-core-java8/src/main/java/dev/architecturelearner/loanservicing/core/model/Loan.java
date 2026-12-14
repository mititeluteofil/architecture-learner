package dev.architecturelearner.loanservicing.core.model;

import dev.architecturelearner.loanservicing.core.model.exceptions.CurrencyMismatchException;
import dev.architecturelearner.loanservicing.core.model.exceptions.IllegalStateException;
import dev.architecturelearner.loanservicing.core.model.exceptions.InvalidOperationException;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Objects;

import static dev.architecturelearner.loanservicing.core.model.LoanStatus.*;
/**
 * Aggregate root for a loan in the Java 8 baseline project.
 */
public final class Loan {

    private final LoanId id;
    private final Money principal;
    private final Money outstandingBalance;
    private final LoanStatus status;
    private final LocalDate startDate;

    /*
    Draft constructor
     */
    public Loan(LoanId id,
                Money principal,
                Money outstandingBalance) {
        this.id = Objects.requireNonNull(id, "id");
        this.principal = Objects.requireNonNull(principal, "principal");
        this.outstandingBalance = Objects.requireNonNull(outstandingBalance, "outstandingBalance");
        this.status = DRAFT;
        this.startDate = LocalDate.now();
    }

    /*
    Main constructor
     */
    public Loan(LoanId id,
                Money principal,
                Money outstandingBalance,
                LoanStatus status,
                LocalDate startDate) {
        this.id = Objects.requireNonNull(id, "id");
        this.principal = Objects.requireNonNull(principal, "principal");
        this.outstandingBalance = Objects.requireNonNull(outstandingBalance, "outstandingBalance");
        this.status = Objects.requireNonNull(status, "status");
        this.startDate = Objects.requireNonNull(startDate, "startDate");
        // TODO LEARNER: define construction invariants for principal, outstanding balance, allowed initial status, and date semantics.
        if (principal.getAmount().compareTo(BigDecimal.ZERO) > 0) {
            throw new IllegalStateException(IllegalStateException.INVALID_VALUE,
                "principal");
        }
        if (outstandingBalance.getAmount().compareTo(BigDecimal.ZERO) > 0) {
            throw new IllegalStateException(IllegalStateException.INVALID_VALUE,
                "outstandingBalance");
        }
        if (LoanStatus.ACTIVE.compareTo(getStatus()) <= 0) {
            throw new IllegalStateException(IllegalStateException.INVALID_VALUE,
                "outstandingBalance");
        }
    }

    public LoanId getId() {
        return id;
    }

    public Money getPrincipal() {
        return principal;
    }

    public Money getOutstandingBalance() {
        return outstandingBalance;
    }

    public LoanStatus getStatus() {
        return status;
    }

    public LocalDate getStartDate() {
        return startDate;
    }

    public Loan activate(LocalDate activatedOn) {
        if (DRAFT.equals(getStatus())) {
            return new Loan(getId(),
                getPrincipal(),
                getOutstandingBalance(),
                ACTIVE,
                activatedOn);
        }

        throw new IllegalStateException(IllegalStateException.STATUS_TRANSITION,
            getStatus(),
            ACTIVE);
    }

    public Loan applyPayment(Money paymentAmount, LocalDate receivedOn) throws CurrencyMismatchException {
        if (getStatus().equals(ACTIVE)) {
            getOutstandingBalance().subtract(paymentAmount);
            return new Loan(getId(),
                getPrincipal(),
                getOutstandingBalance(),
                getStatus(),
                getStartDate());
        }

        throw new InvalidOperationException(InvalidOperationException.PAYMENT_STATUS_FAILURE,
            getStatus());
    }

    public Loan markDelinquent(LocalDate delinquentOn) throws InvalidOperationException {
        LoanStatus status = getStatus();
        if (ACTIVE.equals(status) || PAID_IN_FULL.equals(status)) {
            return new Loan(getId(),
                getPrincipal(),
                getOutstandingBalance(),
                DELINQUENT,
                getStartDate());
        }

        throw new IllegalStateException(IllegalStateException.STATUS_TRANSITION,
            getStatus(),
            DELINQUENT);
    }

    public Loan close(LocalDate closedOn) throws InvalidOperationException {
        if (PAID_IN_FULL.equals(getStatus())) {
            return new Loan(getId(),
                getPrincipal(),
                getOutstandingBalance(),
                LoanStatus.CLOSED,
                getStartDate());
        }

        throw new IllegalStateException(IllegalStateException.STATUS_TRANSITION,
            getStatus(),
            LoanStatus.CLOSED);

    }
}

