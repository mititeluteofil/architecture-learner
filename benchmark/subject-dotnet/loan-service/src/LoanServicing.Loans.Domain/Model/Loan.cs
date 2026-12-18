using System.Diagnostics;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Service;

namespace LoanServicing.Loans.Domain.Model;

/// <summary>
/// Loan aggregate root (ADR-0005, ADR-0009): identity-based equality, mutable; commands change the loan in place
/// and record events (ADR-0011). It owns its repayment schedule. Transitions follow ADR-0003 (plus cure) as one
/// switch over every LoanState (ADR-0006).
/// </summary>
public sealed class Loan
{
    private readonly List<LoanEvent> _events = [];

    private Loan(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
        RepaymentSchedule schedule, LoanState state)
    {
        Id = id;
        Borrower = borrower;
        Principal = principal;
        Rate = rate;
        Term = term;
        Schedule = schedule;
        State = state;
    }

    public LoanId Id { get; }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public InterestRate Rate { get; }

    public Term Term { get; }

    public RepaymentSchedule Schedule { get; private set; }

    /// <summary>Principal not yet repaid: principal minus principal paid.</summary>
    public Money OutstandingBalance => Schedule.OutstandingPrincipal();

    public LoanState State { get; private set; }

    /// <summary>Optimistic-lock version (ADR-0019): 0 until first saved, then the stored version.</summary>
    public long Version { get; private set; }

    /// <summary>Rebuilds a stored loan without recording events; used by persistence only (ADR-0017).</summary>
    public static Loan Rehydrate(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
        RepaymentSchedule schedule, LoanState state, long version) =>
        new(id, borrower, principal, rate, term, schedule, state) { Version = version };

    /// <summary>Called by persistence after a successful save with the version now stored (ADR-0019).</summary>
    public void MarkPersisted(long storedVersion) => Version = storedVersion;

    public static Loan Originate(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
        DateOnly firstDue)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        if (!principal.IsPositive)
        {
            throw new InvalidAmount("Principal must be positive");
        }

        var schedule = RepaymentSchedule.Annuity(principal, rate, term, firstDue);
        var loan = new Loan(id, borrower, principal, rate, term, schedule, new LoanState.Draft());
        loan._events.Add(new LoanOriginated(id, borrower, principal, rate, term, firstDue));
        return loan;
    }

    /// <summary>Returns the events recorded since the last pull and clears them (ADR-0011).</summary>
    public IReadOnlyList<LoanEvent> PullEvents()
    {
        var pulled = _events.ToArray();
        _events.Clear();
        return pulled;
    }

    public void Activate(DateOnly on)
    {
        switch (State)
        {
            case LoanState.Draft:
                State = new LoanState.Active(on);
                _events.Add(new LoanActivated(Id, on));
                break;
            case LoanState.Active:
            case LoanState.Delinquent:
            case LoanState.PaidInFull:
            case LoanState.Closed:
                Refuse<object>("Active");
                break;
            default:
                throw new UnreachableException();
        }
    }

    internal void MarkDelinquent(DateOnly on, int daysPastDue)
    {
        switch (State)
        {
            case LoanState.Active:
                State = new LoanState.Delinquent(on, daysPastDue);
                _events.Add(new LoanDelinquent(Id, on, daysPastDue));
                break;
            case LoanState.Draft:
            case LoanState.Delinquent:
            case LoanState.PaidInFull:
            case LoanState.Closed:
                Refuse<object>("Delinquent");
                break;
            default:
                throw new UnreachableException();
        }
    }

    internal void Cure(DateOnly on)
    {
        switch (State)
        {
            case LoanState.Delinquent:
                State = new LoanState.Active(on);
                _events.Add(new LoanCured(Id, on));
                break;
            case LoanState.Draft:
            case LoanState.Active:
            case LoanState.PaidInFull:
            case LoanState.Closed:
                Refuse<object>("Active");
                break;
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>
    /// Waterfall (ADR-0026): oldest unsettled installment first, interest then principal. Whatever is left once
    /// every installment is settled is returned as excess.
    /// </summary>
    public PaymentApplication ApplyPayment(PaymentId paymentId, Money amount, DateOnly on) => State switch
    {
        LoanState.Active => Pay(paymentId, amount, on),
        LoanState.Delinquent => Pay(paymentId, amount, on),
        LoanState.Draft => Refuse<PaymentApplication>("PaidInFull"),
        LoanState.PaidInFull => Refuse<PaymentApplication>("PaidInFull"),
        LoanState.Closed => Refuse<PaymentApplication>("PaidInFull"),
        _ => throw new UnreachableException(),
    };

    /// <summary>Active loans 30+ days past due become delinquent; delinquent loans back under the threshold are cured.</summary>
    public void EvaluateDelinquency(DateOnly today, DelinquencyPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        switch (State)
        {
            case LoanState.Active:
                var days = DaysPastDue(today);
                if (policy.IsDelinquent(days))
                {
                    MarkDelinquent(today, (int)days);
                }

                break;
            case LoanState.Delinquent:
                if (!policy.IsDelinquent(DaysPastDue(today)))
                {
                    Cure(today);
                }

                break;
            case LoanState.Draft:
            case LoanState.PaidInFull:
            case LoanState.Closed:
                break;
            default:
                throw new UnreachableException();
        }
    }

    public void Close(DateOnly on)
    {
        switch (State)
        {
            case LoanState.PaidInFull:
                State = new LoanState.Closed(on);
                _events.Add(new LoanClosed(Id, on));
                break;
            case LoanState.Draft:
            case LoanState.Active:
            case LoanState.Delinquent:
            case LoanState.Closed:
                Refuse<object>("Closed");
                break;
            default:
                throw new UnreachableException();
        }
    }

    public override bool Equals(object? obj) =>
        ReferenceEquals(this, obj) || (obj is Loan other && Id.Equals(other.Id));

    public override int GetHashCode() => Id.GetHashCode();

    private long DaysPastDue(DateOnly today)
    {
        var oldest = Schedule.OldestUnsettled();
        if (oldest is null || oldest.DueDate >= today)
        {
            return 0;
        }

        return (long)today.DayNumber - oldest.DueDate.DayNumber;
    }

    private PaymentApplication Pay(PaymentId paymentId, Money amount, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(amount);
        if (!amount.Currency.Equals(Principal.Currency))
        {
            throw new CurrencyMismatch(Principal.Currency.Code, amount.Currency.Code);
        }

        if (!amount.IsPositive)
        {
            throw new InvalidAmount("Payment must be positive");
        }

        var left = amount;
        var updated = Schedule.Installments.ToList();
        var lines = new List<InstallmentAllocation>();
        for (var i = 0; i < updated.Count && left.IsPositive; i++)
        {
            var installment = updated[i];
            if (installment.IsSettled)
            {
                continue;
            }

            var interest = Min(left, installment.InterestOutstanding);
            left = left.Minus(interest);
            var principalPart = Min(left, installment.PrincipalOutstanding);
            left = left.Minus(principalPart);
            updated[i] = installment.WithPayment(interest, principalPart);
            lines.Add(new InstallmentAllocation(installment.Number, interest, principalPart));
        }

        Schedule = new RepaymentSchedule(updated);
        var applied = amount.Minus(left);
        _events.Add(new PaymentApplied(Id, paymentId, applied, left, on));
        if (Schedule.OldestUnsettled() is null)
        {
            State = new LoanState.PaidInFull(on);
            _events.Add(new LoanPaidInFull(Id, on));
        }

        return new PaymentApplication(paymentId, applied, left, lines);
    }

    private static Money Min(Money a, Money b) => a.Amount <= b.Amount ? a : b;

    private T Refuse<T>(string to) => throw new IllegalTransition(State.GetType().Name, to);
}
