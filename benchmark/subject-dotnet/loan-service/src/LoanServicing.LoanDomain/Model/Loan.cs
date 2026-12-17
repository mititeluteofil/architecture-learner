using LoanServicing.LoanDomain.Error;

namespace LoanServicing.LoanDomain.Model;

/// <summary>Loan aggregate. Immutable: every command returns a new instance (ADR-0005, ADR-0003, ADR-0006).</summary>
public sealed class Loan : IEquatable<Loan>
{
    private Loan(LoanId id, BorrowerId borrower, Money principal, Money outstanding, LoanState state)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(outstanding);
        ArgumentNullException.ThrowIfNull(state);
        Id = id;
        Borrower = borrower;
        Principal = principal;
        Outstanding = outstanding;
        State = state;
    }

    public LoanId Id { get; }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public Money Outstanding { get; }

    public LoanState State { get; }

    public static Loan Draft(LoanId id, BorrowerId borrower, Money principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (!principal.IsPositive())
        {
            throw new InvalidAmount("Principal must be positive");
        }

        return new Loan(id, borrower, principal, principal, new Draft());
    }

    public Loan Activate(DateOnly on) => State.Match(
        draft: _ => With(Outstanding, new Active(on)),
        active: _ => Refuse("ACTIVE"),
        delinquent: _ => Refuse("ACTIVE"),
        paidInFull: _ => Refuse("ACTIVE"),
        closed: _ => Refuse("ACTIVE"));

    public Loan ApplyPayment(Money amount, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return State.Match(
            draft: _ => Refuse("PAYMENT"),
            active: a =>
            {
                RequireNotBefore(on, a.Since);
                Money rest = RemainingAfter(amount);
                return rest.IsZero() ? With(rest, new PaidInFull(on)) : With(rest, new Active(a.Since));
            },
            delinquent: d =>
            {
                RequireNotBefore(on, d.Since);
                Money rest = RemainingAfter(amount);
                return rest.IsZero() ? With(rest, new PaidInFull(on)) : With(rest, d);
            },
            paidInFull: _ => Refuse("PAYMENT"),
            closed: _ => Refuse("PAYMENT"));
    }

    public Loan MarkDelinquent(DateOnly on, int daysPastDue)
    {
        if (daysPastDue < 1)
        {
            throw new ArgumentException("daysPastDue must be at least 1");
        }

        return State.Match(
            draft: _ => Refuse("DELINQUENT"),
            active: a =>
            {
                RequireNotBefore(on, a.Since);
                return With(Outstanding, new Delinquent(on, daysPastDue));
            },
            delinquent: _ => Refuse("DELINQUENT"),
            paidInFull: _ => Refuse("DELINQUENT"),
            closed: _ => Refuse("DELINQUENT"));
    }

    public Loan Cure(DateOnly on) => State.Match(
        draft: _ => Refuse("ACTIVE"),
        active: _ => Refuse("ACTIVE"),
        delinquent: d =>
        {
            RequireNotBefore(on, d.Since);
            return With(Outstanding, new Active(on));
        },
        paidInFull: _ => Refuse("ACTIVE"),
        closed: _ => Refuse("ACTIVE"));

    public Loan Close(DateOnly on) => State.Match(
        draft: _ => Refuse("CLOSED"),
        active: _ => Refuse("CLOSED"),
        delinquent: _ => Refuse("CLOSED"),
        paidInFull: p =>
        {
            RequireNotBefore(on, p.On);
            return With(Outstanding, new Closed(on));
        },
        closed: _ => Refuse("CLOSED"));

    public bool Equals(Loan? other) => ReferenceEquals(this, other) || (other is not null && Id.Equals(other.Id));

    public override bool Equals(object? obj) => Equals(obj as Loan);

    public override int GetHashCode() => Id.GetHashCode();

    public override string ToString() => "Loan[" + Id + ", " + State + "]";

    private static void RequireNotBefore(DateOnly on, DateOnly since)
    {
        if (on < since)
        {
            throw new ArgumentException("Date " + LoanState.Iso(on) + " is before " + LoanState.Iso(since));
        }
    }

    private Money RemainingAfter(Money payment)
    {
        if (!payment.IsPositive())
        {
            throw new InvalidAmount("Payment must be positive");
        }

        if (payment.CompareTo(Outstanding) > 0)
        {
            throw new InvalidAmount("Payment " + Money.Text(payment.Amount) + " exceeds outstanding " + Money.Text(Outstanding.Amount));
        }

        return Outstanding.Minus(payment);
    }

    private Loan With(Money newOutstanding, LoanState newState) => new(Id, Borrower, Principal, newOutstanding, newState);

    private Loan Refuse(string to) => throw new IllegalTransition(State.Name, to);
}
