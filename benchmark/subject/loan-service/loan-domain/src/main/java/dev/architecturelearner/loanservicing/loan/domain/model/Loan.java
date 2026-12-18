package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;

import java.time.LocalDate;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.List;
import java.util.Objects;

/**
 * Loan aggregate root. Mutable: commands change state and record events (ADR-0009, ADR-0011).
 * Every command validates before it mutates, so a rejected command leaves the loan untouched.
 */
public final class Loan {

    private final LoanId id;
    private final BorrowerId borrower;
    private final Money principal;
    private final InterestRate rate;
    private final Term term;
    private RepaymentSchedule schedule;
    private LoanState state;
    private long version;
    /** Version as loaded from the store; -1 for a loan that was never stored. */
    private final long storedVersion;
    private final List<LoanEvent> events = new ArrayList<>();

    private Loan(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                 RepaymentSchedule schedule, LoanState state, long version, long storedVersion) {
        this.id = Objects.requireNonNull(id, "id");
        this.borrower = Objects.requireNonNull(borrower, "borrower");
        this.principal = Objects.requireNonNull(principal, "principal");
        this.rate = Objects.requireNonNull(rate, "rate");
        this.term = Objects.requireNonNull(term, "term");
        this.schedule = Objects.requireNonNull(schedule, "schedule");
        this.state = Objects.requireNonNull(state, "state");
        this.version = version;
        this.storedVersion = storedVersion;
    }

    public static Loan originate(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                                 LocalDate firstDue) {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(borrower, "borrower");
        Objects.requireNonNull(principal, "principal");
        Objects.requireNonNull(rate, "rate");
        Objects.requireNonNull(term, "term");
        Objects.requireNonNull(firstDue, "firstDue");
        if (!principal.isPositive()) {
            throw new InvalidAmount("Principal must be positive");
        }
        RepaymentSchedule schedule = RepaymentSchedule.annuity(principal, rate, term, firstDue);
        Loan loan = new Loan(id, borrower, principal, rate, term, schedule, new Draft(), 0, -1);
        loan.record(new LoanOriginated(id, borrower, principal, rate, term, firstDue));
        return loan;
    }

    /** Rebuilds a stored loan. Records no events; used by repositories (in-memory now, JDBC in P5). */
    public static Loan restore(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                               RepaymentSchedule schedule, LoanState state, long version) {
        return new Loan(id, borrower, principal, rate, term, schedule, state, version, version);
    }

    public void activate(LocalDate on) {
        Objects.requireNonNull(on, "on");
        if (!(state instanceof Draft)) {
            throw refuse("ACTIVE");
        }
        state = new Active(on);
        record(new LoanActivated(id, on));
    }

    /**
     * Applies a payment: for the oldest unsettled installment first, interest then principal (ADR-0026).
     * Whatever is left once the loan is settled is returned as {@code excess}.
     */
    public PaymentApplication applyPayment(PaymentId paymentId, Money amount, LocalDate on) {
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(on, "on");
        LocalDate since = switch (state) {
            case Active a -> a.since();
            case Delinquent d -> d.since();
            case Draft d -> throw refuse("PAYMENT");
            case PaidInFull p -> throw refuse("PAYMENT");
            case Closed c -> throw refuse("PAYMENT");
        };
        requireNotBefore(on, since);
        if (!amount.currency().equals(principal.currency())) {
            throw new CurrencyMismatch(amount.currency().getCurrencyCode() + " vs "
                    + principal.currency().getCurrencyCode());
        }
        if (!amount.isPositive()) {
            throw new InvalidAmount("Payment must be positive");
        }

        Money remaining = amount;
        List<Installment> updated = new ArrayList<>(schedule.installments());
        List<InstallmentAllocation> lines = new ArrayList<>();
        for (int idx = 0; idx < updated.size() && !remaining.isZero(); idx++) {
            Installment installment = updated.get(idx);
            if (installment.isSettled()) {
                continue;
            }
            Money interest = smaller(remaining, installment.interestOutstanding());
            remaining = remaining.minus(interest);
            Money principalPart = smaller(remaining, installment.principalOutstanding());
            remaining = remaining.minus(principalPart);
            updated.set(idx, installment.pay(interest, principalPart));
            lines.add(new InstallmentAllocation(installment.number(), interest, principalPart));
        }

        // Nothing below can fail, so state is only changed once the whole payment is valid.
        PaymentApplication result = new PaymentApplication(paymentId, amount.minus(remaining), remaining, lines);
        schedule = new RepaymentSchedule(updated);
        record(new PaymentApplied(id, paymentId, result.applied(), result.excess(), on));
        if (schedule.isSettled()) {
            state = new PaidInFull(on);
            record(new LoanPaidInFull(id, on));
        }
        return result;
    }

    /**
     * Marks the loan delinquent when its oldest unsettled installment is past due by the policy threshold,
     * and cures it when that is no longer the case. Does nothing on draft, paid or closed loans.
     */
    public void evaluateDelinquency(LocalDate today, DelinquencyPolicy policy) {
        Objects.requireNonNull(today, "today");
        Objects.requireNonNull(policy, "policy");
        LocalDate since = switch (state) {
            case Active a -> a.since();
            case Delinquent d -> d.since();
            case Draft d -> null;
            case PaidInFull p -> null;
            case Closed c -> null;
        };
        if (since == null) {
            return;
        }
        requireNotBefore(today, since);
        int daysPastDue = schedule.oldestUnsettled()
                .map(i -> (int) Math.max(0, ChronoUnit.DAYS.between(i.dueDate(), today)))
                .orElse(0);
        boolean delinquent = policy.isDelinquent(daysPastDue);
        switch (state) {
            case Active a when delinquent -> {
                state = new Delinquent(today, daysPastDue);
                record(new LoanDelinquent(id, today, daysPastDue));
            }
            case Delinquent d when delinquent -> {
                if (d.daysPastDue() != daysPastDue) {
                    state = new Delinquent(d.since(), daysPastDue);
                    version++;
                }
            }
            case Delinquent d -> {
                state = new Active(today);
                record(new LoanCured(id, today));
            }
            default -> { }
        }
    }

    public void close(LocalDate on) {
        Objects.requireNonNull(on, "on");
        if (!(state instanceof PaidInFull paid)) {
            throw refuse("CLOSED");
        }
        requireNotBefore(on, paid.on());
        state = new Closed(on);
        record(new LoanClosed(id, on));
    }

    /** Returns the events recorded since the last call and forgets them (ADR-0011). */
    public List<LoanEvent> pullEvents() {
        List<LoanEvent> pulled = List.copyOf(events);
        events.clear();
        return pulled;
    }

    /** Number of state changes so far; repositories use it for optimistic locking (ADR-0019). */
    public long version() {
        return version;
    }

    /**
     * The version this loan had when it was loaded, or -1 if it was never stored. Unlike {@link #version()} it
     * does not move with commands, so a repository can use it as the expected version in its lock check.
     */
    public long storedVersion() {
        return storedVersion;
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

    public InterestRate rate() {
        return rate;
    }

    public Term term() {
        return term;
    }

    public RepaymentSchedule schedule() {
        return schedule;
    }

    /** Principal not yet paid: principal minus principal paid. */
    public Money outstanding() {
        return schedule.outstandingPrincipal();
    }

    public LoanState state() {
        return state;
    }

    private void record(LoanEvent event) {
        events.add(event);
        version++;
    }

    private static Money smaller(Money a, Money b) {
        return a.compareTo(b) <= 0 ? a : b;
    }

    private IllegalTransition refuse(String to) {
        return new IllegalTransition(stateName(), to);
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
