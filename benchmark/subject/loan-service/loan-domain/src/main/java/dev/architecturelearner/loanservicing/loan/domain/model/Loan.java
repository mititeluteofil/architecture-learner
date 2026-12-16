package dev.architecturelearner.loanservicing.loan.domain.model;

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
import java.util.ArrayList;
import java.util.List;
import java.util.Objects;

/**
 * Loan aggregate root (ADR-0009): mutable, equal by id only, owns its repayment schedule. Commands
 * change the loan and record events for the application to pull (ADR-0011). Every state-dependent
 * command is one exhaustive {@code switch} over {@link LoanState} with no {@code default} branch (ADR-0006).
 * A rejected command leaves the loan and its events untouched.
 */
public final class Loan {

    private final LoanId id;
    private final BorrowerId borrower;
    private final Money principal;
    private final InterestRate rate;
    private final Term term;
    private final List<LoanEvent> events = new ArrayList<>();
    private final long version;
    private RepaymentSchedule schedule;
    private LoanState state;

    private Loan(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                 RepaymentSchedule schedule, LoanState state, long version) {
        this.id = id;
        this.borrower = borrower;
        this.principal = principal;
        this.rate = rate;
        this.term = term;
        this.schedule = schedule;
        this.state = state;
        this.version = version;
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
            throw new InvalidAmount("Principal must be positive but was " + principal);
        }
        Loan loan = new Loan(id, borrower, principal, rate, term,
                RepaymentSchedule.annuity(principal, rate, term, firstDue), new Draft(), 0);
        loan.events.add(new LoanOriginated(id, borrower, principal, rate, term));
        return loan;
    }

    /**
     * Rebuilds a stored loan for a repository (ADR-0017). Records no events and applies no rules beyond
     * consistency of the parts: the data was valid when it was saved.
     *
     * @param version the stored version (ADR-0019); 0 means never saved
     */
    public static Loan reconstitute(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                                    RepaymentSchedule schedule, LoanState state, long version) {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(borrower, "borrower");
        Objects.requireNonNull(principal, "principal");
        Objects.requireNonNull(rate, "rate");
        Objects.requireNonNull(term, "term");
        Objects.requireNonNull(schedule, "schedule");
        Objects.requireNonNull(state, "state");
        if (version < 0) {
            throw new IllegalArgumentException("Version must not be negative but was " + version);
        }
        if (!schedule.currency().equals(principal.currency())) {
            throw new IllegalArgumentException("Schedule currency " + schedule.currency()
                    + " differs from principal currency " + principal.currency());
        }
        return new Loan(id, borrower, principal, rate, term, schedule, state, version);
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

    /** Principal still to be repaid, derived from the schedule. */
    public Money outstanding() {
        return schedule.outstandingPrincipal();
    }

    public LoanState state() {
        return state;
    }

    /** Optimistic-locking version (ADR-0019); 0 for a new loan. */
    public long version() {
        return version;
    }

    /** Returns the events recorded since the last pull and clears them. */
    public List<LoanEvent> pullEvents() {
        List<LoanEvent> pulled = List.copyOf(events);
        events.clear();
        return pulled;
    }

    public void activate(LocalDate on) {
        Objects.requireNonNull(on, "on");
        switch (state) {
            case Draft d -> {
                state = new Active(on);
                events.add(new LoanActivated(id, on));
            }
            case Active a -> throw illegal("Active");
            case Delinquent d -> throw illegal("Active");
            case PaidInFull p -> throw illegal("Active");
            case Closed c -> throw illegal("Active");
        }
    }

    /** Waterfall of ADR-0026: interest then principal, oldest installment first; the surplus is returned as excess. */
    public PaymentApplication applyPayment(PaymentId paymentId, Money amount, LocalDate on) {
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(on, "on");
        if (!amount.isPositive()) {
            throw new InvalidAmount("Payment must be positive but was " + amount);
        }
        return switch (state) {
            case Draft d -> throw illegal("PaidInFull");
            case Active a -> {
                requireNotBefore(on, a.since());
                yield allocate(paymentId, amount, on);
            }
            case Delinquent d -> {
                requireNotBefore(on, d.since());
                yield allocate(paymentId, amount, on);
            }
            case PaidInFull p -> throw illegal("PaidInFull");
            case Closed c -> throw illegal("PaidInFull");
        };
    }

    /**
     * Marks an active loan delinquent when the policy says so, and cures a delinquent one once it no
     * longer does. Does nothing for a draft, paid-in-full or closed loan.
     */
    public void evaluateDelinquency(LocalDate today, DelinquencyPolicy policy) {
        Objects.requireNonNull(today, "today");
        Objects.requireNonNull(policy, "policy");
        switch (state) {
            case Draft d -> { }
            case Active a -> {
                requireNotBefore(today, a.since());
                int days = schedule.daysPastDue(today);
                if (policy.isDelinquent(days)) {
                    state = new Delinquent(today, days);
                    events.add(new LoanDelinquent(id, days, today));
                }
            }
            case Delinquent d -> {
                requireNotBefore(today, d.since());
                int days = schedule.daysPastDue(today);
                if (policy.isDelinquent(days)) {
                    state = new Delinquent(d.since(), days);
                } else {
                    state = new Active(today);
                    events.add(new LoanCured(id, today));
                }
            }
            case PaidInFull p -> { }
            case Closed c -> { }
        }
    }

    public void close(LocalDate on) {
        Objects.requireNonNull(on, "on");
        switch (state) {
            case Draft d -> throw illegal("Closed");
            case Active a -> throw illegal("Closed");
            case Delinquent d -> throw illegal("Closed");
            case PaidInFull p -> {
                requireNotBefore(on, p.on());
                state = new Closed(on);
                events.add(new LoanClosed(id, on));
            }
            case Closed c -> throw illegal("Closed");
        }
    }

    private PaymentApplication allocate(PaymentId paymentId, Money amount, LocalDate on) {
        // Everything is computed before any field is assigned, so a rejection changes nothing.
        RepaymentSchedule.Allocated result = schedule.allocate(amount);
        Money applied = amount.minus(result.excess());
        PaymentApplication application = new PaymentApplication(paymentId, applied, result.excess(), result.lines());
        boolean cleared = result.schedule().outstandingPrincipal().isZero();

        schedule = result.schedule();
        events.add(new PaymentApplied(id, paymentId, applied, result.excess(), on));
        if (cleared) {
            state = new PaidInFull(on);
            events.add(new LoanPaidInFull(id, on));
        }
        return application;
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
        return "Loan[" + id + ", " + state.stateName() + ", outstanding=" + outstanding() + "]";
    }
}
