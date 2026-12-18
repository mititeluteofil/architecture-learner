using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Event;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanDomain.Model;

/// <summary>
/// Loan aggregate root. Mutable: commands change state and record events (ADR-0009, ADR-0011).
/// Every command validates before it mutates, so a rejected command leaves the loan untouched.
/// </summary>
public sealed class Loan : IEquatable<Loan>
{
    private readonly List<LoanEvent> _events = [];

    private Loan(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term, RepaymentSchedule schedule, LoanState state, long version, long storedVersion)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(state);
        Id = id;
        Borrower = borrower;
        Principal = principal;
        Rate = rate;
        Term = term;
        Schedule = schedule;
        State = state;
        Version = version;
        StoredVersion = storedVersion;
    }

    public LoanId Id { get; }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public InterestRate Rate { get; }

    public Term Term { get; }

    public RepaymentSchedule Schedule { get; private set; }

    public LoanState State { get; private set; }

    /// <summary>Number of state changes so far; repositories use it for optimistic locking (ADR-0019).</summary>
    public long Version { get; private set; }

    /// <summary>
    /// The version this loan had when it was loaded, or -1 if it was never stored. Unlike <see cref="Version"/> it
    /// does not move with commands, so a repository can use it as the expected version in its lock check.
    /// </summary>
    public long StoredVersion { get; }

    /// <summary>Principal not yet paid: principal minus principal paid.</summary>
    public Money Outstanding => Schedule.OutstandingPrincipal();

    public static Loan Originate(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term, DateOnly firstDue)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        if (!principal.IsPositive())
        {
            throw new InvalidAmount("Principal must be positive");
        }

        RepaymentSchedule schedule = RepaymentSchedule.Annuity(principal, rate, term, firstDue);
        var loan = new Loan(id, borrower, principal, rate, term, schedule, new Draft(), 0, -1);
        loan.Record(new LoanOriginated(id, borrower, principal, rate, term, firstDue));
        return loan;
    }

    /// <summary>Rebuilds a stored loan. Records no events; used by repositories (in-memory now, JDBC in P5).</summary>
    public static Loan Restore(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term, RepaymentSchedule schedule, LoanState state, long version) =>
        new(id, borrower, principal, rate, term, schedule, state, version, version);

    public void Activate(DateOnly on)
    {
        if (State is not Draft)
        {
            throw Refuse("ACTIVE");
        }

        State = new Active(on);
        Record(new LoanActivated(Id, on));
    }

    /// <summary>
    /// Applies a payment: for the oldest unsettled installment first, interest then principal (ADR-0026).
    /// Whatever is left once the loan is settled is returned as <c>Excess</c>.
    /// </summary>
    public PaymentApplication ApplyPayment(PaymentId paymentId, Money amount, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(amount);
        DateOnly since = State.Match<DateOnly>(
            draft: _ => throw Refuse("PAYMENT"),
            active: a => a.Since,
            delinquent: d => d.Since,
            paidInFull: _ => throw Refuse("PAYMENT"),
            closed: _ => throw Refuse("PAYMENT"));
        RequireNotBefore(on, since);
        if (!amount.Currency.Equals(Principal.Currency))
        {
            throw new CurrencyMismatch(amount.Currency.CurrencyCode + " vs " + Principal.Currency.CurrencyCode);
        }

        if (!amount.IsPositive())
        {
            throw new InvalidAmount("Payment must be positive");
        }

        Money remaining = amount;
        var updated = new List<Installment>(Schedule.Installments);
        var lines = new List<InstallmentAllocation>();
        for (int idx = 0; idx < updated.Count && !remaining.IsZero(); idx++)
        {
            Installment installment = updated[idx];
            if (installment.IsSettled())
            {
                continue;
            }

            Money interest = Smaller(remaining, installment.InterestOutstanding());
            remaining = remaining.Minus(interest);
            Money principalPart = Smaller(remaining, installment.PrincipalOutstanding());
            remaining = remaining.Minus(principalPart);
            updated[idx] = installment.Pay(interest, principalPart);
            lines.Add(new InstallmentAllocation(installment.Number, interest, principalPart));
        }

        // Nothing below can fail, so state is only changed once the whole payment is valid.
        var result = new PaymentApplication(paymentId, amount.Minus(remaining), remaining, lines);
        Schedule = new RepaymentSchedule(updated);
        Record(new PaymentApplied(Id, paymentId, result.Applied, result.Excess, on));
        if (Schedule.IsSettled())
        {
            State = new PaidInFull(on);
            Record(new LoanPaidInFull(Id, on));
        }

        return result;
    }

    /// <summary>
    /// Marks the loan delinquent when its oldest unsettled installment is past due by the policy threshold,
    /// and cures it when that is no longer the case. Does nothing on draft, paid or closed loans.
    /// </summary>
    public void EvaluateDelinquency(DateOnly today, DelinquencyPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        DateOnly? since = State.Match<DateOnly?>(
            draft: _ => null,
            active: a => a.Since,
            delinquent: d => d.Since,
            paidInFull: _ => null,
            closed: _ => null);
        if (since is null)
        {
            return;
        }

        RequireNotBefore(today, since.Value);
        Installment? oldest = Schedule.OldestUnsettled();
        int daysPastDue = oldest is null ? 0 : Math.Max(0, today.DayNumber - oldest.DueDate.DayNumber);
        bool delinquent = policy.IsDelinquent(daysPastDue);
        switch (State)
        {
            case Active when delinquent:
                State = new Delinquent(today, daysPastDue);
                Record(new LoanDelinquent(Id, today, daysPastDue));
                break;
            case Delinquent d when delinquent:
                if (d.DaysPastDue != daysPastDue)
                {
                    State = new Delinquent(d.Since, daysPastDue);
                    Version++;
                }

                break;
            case Delinquent:
                State = new Active(today);
                Record(new LoanCured(Id, today));
                break;
            default:
                break;
        }
    }

    public void Close(DateOnly on)
    {
        if (State is not PaidInFull paid)
        {
            throw Refuse("CLOSED");
        }

        RequireNotBefore(on, paid.On);
        State = new Closed(on);
        Record(new LoanClosed(Id, on));
    }

    /// <summary>Returns the events recorded since the last call and forgets them (ADR-0011).</summary>
    public IReadOnlyList<LoanEvent> PullEvents()
    {
        IReadOnlyList<LoanEvent> pulled = Array.AsReadOnly(_events.ToArray());
        _events.Clear();
        return pulled;
    }

    public bool Equals(Loan? other) => ReferenceEquals(this, other) || (other is not null && Id.Equals(other.Id));

    public override bool Equals(object? obj) => Equals(obj as Loan);

    public override int GetHashCode() => Id.GetHashCode();

    public override string ToString() => "Loan[" + Id + ", " + State + "]";

    private static Money Smaller(Money a, Money b) => a.CompareTo(b) <= 0 ? a : b;

    private static void RequireNotBefore(DateOnly on, DateOnly since)
    {
        if (on < since)
        {
            throw new ArgumentException("Date " + LoanState.Iso(on) + " is before " + LoanState.Iso(since));
        }
    }

    private void Record(LoanEvent loanEvent)
    {
        _events.Add(loanEvent);
        Version++;
    }

    private IllegalTransition Refuse(string to) => new(State.Name, to);
}
