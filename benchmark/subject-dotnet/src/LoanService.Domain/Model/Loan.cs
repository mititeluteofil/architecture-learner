using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Model;

/// <summary>
/// Loan aggregate root (ADR-0009): mutable, equal by id only, owns its repayment schedule. Commands
/// change the loan and record events for the application to pull (ADR-0011). Every state-dependent
/// command is one <c>switch</c> over <see cref="LoanState"/> (ADR-0006); C# cannot prove it
/// exhaustive, hence the <c>default</c> arm. A rejected command leaves the loan and its events untouched.
/// </summary>
public sealed class Loan : IEquatable<Loan>
{
    private readonly List<LoanEvent> _events = [];

    public LoanId Id { get; }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public InterestRate Rate { get; }

    public Term Term { get; }

    public RepaymentSchedule Schedule { get; private set; }

    /// <summary>Principal still to be repaid, derived from the schedule.</summary>
    public Money Outstanding => Schedule.OutstandingPrincipal;

    public LoanState State { get; private set; }

    /// <summary>Optimistic-locking version (ADR-0019); 0 for a new loan.</summary>
    public long Version { get; }

    private Loan(
        LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term, RepaymentSchedule schedule,
        LoanState state, long version)
    {
        Id = id;
        Borrower = borrower;
        Principal = principal;
        Rate = rate;
        Term = term;
        Schedule = schedule;
        State = state;
        Version = version;
    }

    public static Loan Originate(
        LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term, DateOnly firstDue)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        if (!principal.IsPositive)
        {
            throw new InvalidAmount($"Principal must be positive but was {principal}");
        }

        var loan = new Loan(
            id, borrower, principal, rate, term, RepaymentSchedule.Annuity(principal, rate, term, firstDue), new Draft(), 0);
        loan._events.Add(new LoanOriginated(id, borrower, principal, rate, term));
        return loan;
    }

    /// <summary>
    /// Rebuilds a stored loan (ADR-0017). Records no events and applies no command rules; the state is taken as
    /// stored. <paramref name="version"/> is the stored version (ADR-0019); 0 means never saved.
    /// </summary>
    public static Loan Reconstitute(
        LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
        RepaymentSchedule schedule, LoanState state, long version)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(state);
        if (version < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(version), version, $"Version must not be negative but was {version}");
        }

        if (!schedule.Currency.Equals(principal.Currency))
        {
            throw new ArgumentException(
                $"Schedule currency {schedule.Currency} differs from principal currency {principal.Currency}", nameof(schedule));
        }

        return new Loan(id, borrower, principal, rate, term, schedule, state, version);
    }

    /// <summary>Returns the events recorded since the last pull and clears them.</summary>
    public IReadOnlyList<LoanEvent> PullEvents()
    {
        var pulled = new ReadOnlyCollection<LoanEvent>(_events.ToArray());
        _events.Clear();
        return pulled;
    }

    public void Activate(DateOnly on)
    {
        switch (State)
        {
            case Draft:
                State = new Active(on);
                _events.Add(new LoanActivated(Id, on));
                break;
            case Active:
            case Delinquent:
            case PaidInFull:
            case Closed:
                throw Illegal("Active");
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>Waterfall of ADR-0026: interest then principal, oldest installment first; the surplus is returned as excess.</summary>
    public PaymentApplication ApplyPayment(PaymentId paymentId, Money amount, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(amount);
        if (!amount.IsPositive)
        {
            throw new InvalidAmount($"Payment must be positive but was {amount}");
        }

        switch (State)
        {
            case Draft:
            case PaidInFull:
            case Closed:
                throw Illegal("PaidInFull");
            case Active a:
                RequireNotBefore(on, a.Since);
                return Allocate(paymentId, amount, on);
            case Delinquent d:
                RequireNotBefore(on, d.Since);
                return Allocate(paymentId, amount, on);
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>
    /// Marks an active loan delinquent when the policy says so, and cures a delinquent one once it no
    /// longer does. Does nothing for a draft, paid-in-full or closed loan.
    /// </summary>
    public void EvaluateDelinquency(DateOnly today, DelinquencyPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        switch (State)
        {
            case Draft:
            case PaidInFull:
            case Closed:
                break;
            case Active a:
            {
                RequireNotBefore(today, a.Since);
                var days = Schedule.DaysPastDue(today);
                if (policy.IsDelinquent(days))
                {
                    State = new Delinquent(today, days);
                    _events.Add(new LoanDelinquent(Id, days, today));
                }

                break;
            }

            case Delinquent d:
            {
                RequireNotBefore(today, d.Since);
                var days = Schedule.DaysPastDue(today);
                if (policy.IsDelinquent(days))
                {
                    State = new Delinquent(d.Since, days);
                }
                else
                {
                    State = new Active(today);
                    _events.Add(new LoanCured(Id, today));
                }

                break;
            }

            default:
                throw new UnreachableException();
        }
    }

    public void Close(DateOnly on)
    {
        switch (State)
        {
            case Draft:
            case Active:
            case Delinquent:
            case Closed:
                throw Illegal("Closed");
            case PaidInFull p:
                RequireNotBefore(on, p.On);
                State = new Closed(on);
                _events.Add(new LoanClosed(Id, on));
                break;
            default:
                throw new UnreachableException();
        }
    }

    private PaymentApplication Allocate(PaymentId paymentId, Money amount, DateOnly on)
    {
        // Everything is computed before any field is assigned, so a rejection changes nothing.
        var result = Schedule.Allocate(amount);
        var applied = amount.Minus(result.Excess);
        var application = new PaymentApplication(paymentId, applied, result.Excess, result.Lines);
        var cleared = result.Schedule.OutstandingPrincipal.IsZero;
        Schedule = result.Schedule;
        _events.Add(new PaymentApplied(Id, paymentId, applied, result.Excess, on));
        if (cleared)
        {
            State = new PaidInFull(on);
            _events.Add(new LoanPaidInFull(Id, on));
        }

        return application;
    }

    private IllegalTransition Illegal(string to) => new(State.StateName, to);

    private static void RequireNotBefore(DateOnly on, DateOnly since)
    {
        if (on < since)
        {
            throw new ArgumentException(
                $"Date {Format(on)} is before the current state's date {Format(since)}", nameof(on));
        }
    }

    private static string Format(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public bool Equals(Loan? other) => other is not null && Id.Equals(other.Id);

    public override bool Equals(object? obj) => Equals(obj as Loan);

    public override int GetHashCode() => Id.GetHashCode();

    public override string ToString() => $"Loan[{Id}, {State.StateName}, outstanding={Outstanding}]";
}
