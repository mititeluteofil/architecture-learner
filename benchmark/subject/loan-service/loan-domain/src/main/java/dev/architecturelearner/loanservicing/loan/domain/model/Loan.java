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
import java.util.Optional;

/**
 * Loan aggregate root (ADR-0005, ADR-0009): identity-based equality, mutable; commands change the loan in place
 * and record events (ADR-0011). It owns its repayment schedule. Transitions follow ADR-0003 (plus cure) as one
 * exhaustive switch over LoanState (ADR-0006).
 */
public final class Loan {

    private final LoanId id;
    private final BorrowerId borrower;
    private final Money principal;
    private final InterestRate rate;
    private final Term term;
    private RepaymentSchedule schedule;
    private LoanState state;
    private final List<LoanEvent> events = new ArrayList<>();
    private long version = 0L;

    private Loan(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                 RepaymentSchedule schedule, LoanState state) {
        this.id = Objects.requireNonNull(id, "id");
        this.borrower = Objects.requireNonNull(borrower, "borrower");
        this.principal = Objects.requireNonNull(principal, "principal");
        this.rate = Objects.requireNonNull(rate, "rate");
        this.term = Objects.requireNonNull(term, "term");
        this.schedule = Objects.requireNonNull(schedule, "schedule");
        this.state = Objects.requireNonNull(state, "state");
    }

    /** Rebuilds a stored loan without recording events; used by persistence only (ADR-0017). */
    public static Loan rehydrate(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                                 RepaymentSchedule schedule, LoanState state, long version) {
        Loan loan = new Loan(id, borrower, principal, rate, term, schedule, state);
        loan.version = version;
        return loan;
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
        Loan loan = new Loan(id, borrower, principal, rate, term, schedule, new Draft());
        loan.events.add(new LoanOriginated(id, borrower, principal, rate, term, firstDue));
        return loan;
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

    /** Principal not yet repaid: principal minus principal paid. */
    public Money outstandingBalance() {
        return schedule.outstandingPrincipal();
    }

    public LoanState state() {
        return state;
    }

    /** Optimistic-lock version, managed by persistence from P5 (ADR-0019). */
    public long version() {
        return version;
    }

    /** Called by persistence after a successful save with the version now stored (ADR-0019). */
    public void markPersisted(long storedVersion) {
        this.version = storedVersion;
    }

    /** Returns the events recorded since the last pull and clears them (ADR-0011). */
    public List<LoanEvent> pullEvents() {
        List<LoanEvent> pulled = List.copyOf(events);
        events.clear();
        return pulled;
    }

    public void activate(LocalDate on) {
        switch (state) {
            case Draft d -> {
                state = new Active(on);
                events.add(new LoanActivated(id, on));
            }
            case Active a -> refuse("Active");
            case Delinquent d -> refuse("Active");
            case PaidInFull p -> refuse("Active");
            case Closed c -> refuse("Active");
        }
    }

    void markDelinquent(LocalDate on, int daysPastDue) {
        switch (state) {
            case Active a -> {
                state = new Delinquent(on, daysPastDue);
                events.add(new LoanDelinquent(id, on, daysPastDue));
            }
            case Draft d -> refuse("Delinquent");
            case Delinquent x -> refuse("Delinquent");
            case PaidInFull p -> refuse("Delinquent");
            case Closed c -> refuse("Delinquent");
        }
    }

    void cure(LocalDate on) {
        switch (state) {
            case Delinquent d -> {
                state = new Active(on);
                events.add(new LoanCured(id, on));
            }
            case Draft d -> refuse("Active");
            case Active a -> refuse("Active");
            case PaidInFull p -> refuse("Active");
            case Closed c -> refuse("Active");
        }
    }

    /**
     * Waterfall (ADR-0026): oldest unsettled installment first, interest then principal. Whatever is left once
     * every installment is settled is returned as excess.
     */
    public PaymentApplication applyPayment(PaymentId paymentId, Money amount, LocalDate on) {
        return switch (state) {
            case Active a -> pay(paymentId, amount, on);
            case Delinquent d -> pay(paymentId, amount, on);
            case Draft d -> refuse("PaidInFull");
            case PaidInFull p -> refuse("PaidInFull");
            case Closed c -> refuse("PaidInFull");
        };
    }

    /** Active loans 30+ days past due become delinquent; delinquent loans back under the threshold are cured. */
    public void evaluateDelinquency(LocalDate today, DelinquencyPolicy policy) {
        Objects.requireNonNull(today, "today");
        Objects.requireNonNull(policy, "policy");
        switch (state) {
            case Active a -> {
                long days = daysPastDue(today);
                if (policy.isDelinquent(days)) {
                    markDelinquent(today, (int) days);
                }
            }
            case Delinquent d -> {
                if (!policy.isDelinquent(daysPastDue(today))) {
                    cure(today);
                }
            }
            case Draft d -> { }
            case PaidInFull p -> { }
            case Closed c -> { }
        }
    }

    public void close(LocalDate on) {
        switch (state) {
            case PaidInFull p -> {
                state = new Closed(on);
                events.add(new LoanClosed(id, on));
            }
            case Draft d -> refuse("Closed");
            case Active a -> refuse("Closed");
            case Delinquent d -> refuse("Closed");
            case Closed c -> refuse("Closed");
        }
    }

    private long daysPastDue(LocalDate today) {
        Optional<Installment> oldest = schedule.oldestUnsettled();
        if (oldest.isEmpty() || !oldest.get().dueDate().isBefore(today)) {
            return 0;
        }
        return ChronoUnit.DAYS.between(oldest.get().dueDate(), today);
    }

    private PaymentApplication pay(PaymentId paymentId, Money amount, LocalDate on) {
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(amount, "amount");
        if (!amount.currency().equals(principal.currency())) {
            throw new CurrencyMismatch(principal.currency().getCurrencyCode(), amount.currency().getCurrencyCode());
        }
        if (!amount.isPositive()) {
            throw new InvalidAmount("Payment must be positive");
        }
        Money left = amount;
        List<Installment> updated = new ArrayList<>(schedule.installments());
        List<InstallmentAllocation> lines = new ArrayList<>();
        for (int i = 0; i < updated.size() && left.isPositive(); i++) {
            Installment installment = updated.get(i);
            if (installment.isSettled()) {
                continue;
            }
            Money interest = min(left, installment.interestOutstanding());
            left = left.minus(interest);
            Money principalPart = min(left, installment.principalOutstanding());
            left = left.minus(principalPart);
            updated.set(i, installment.withPayment(interest, principalPart));
            lines.add(new InstallmentAllocation(installment.number(), interest, principalPart));
        }
        schedule = new RepaymentSchedule(updated);
        Money applied = amount.minus(left);
        events.add(new PaymentApplied(id, paymentId, applied, left, on));
        if (schedule.oldestUnsettled().isEmpty()) {
            state = new PaidInFull(on);
            events.add(new LoanPaidInFull(id, on));
        }
        return new PaymentApplication(paymentId, applied, left, lines);
    }

    private static Money min(Money a, Money b) {
        return a.amount().compareTo(b.amount()) <= 0 ? a : b;
    }

    private <T> T refuse(String to) {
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
