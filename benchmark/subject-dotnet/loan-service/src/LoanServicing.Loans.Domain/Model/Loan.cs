using System.Diagnostics;
using LoanServicing.Loans.Domain.Error;

namespace LoanServicing.Loans.Domain.Model;

/// <summary>
/// Loan aggregate (ADR-0005): identity-based equality, immutable; every command returns a new instance.
/// Transitions follow ADR-0003 (plus cure) as one switch listing every LoanState (ADR-0006).
/// </summary>
public sealed class Loan
{
    private Loan(LoanId id, BorrowerId borrower, Money principal, Money outstandingBalance, LoanState state)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(outstandingBalance);
        ArgumentNullException.ThrowIfNull(state);
        Id = id;
        Borrower = borrower;
        Principal = principal;
        OutstandingBalance = outstandingBalance;
        State = state;
    }

    public LoanId Id { get; }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public Money OutstandingBalance { get; }

    public LoanState State { get; }

    public static Loan Draft(LoanId id, BorrowerId borrower, Money principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (!principal.IsPositive)
        {
            throw new InvalidAmount("Principal must be positive");
        }

        return new Loan(id, borrower, principal, principal, new LoanState.Draft());
    }

    public Loan Activate(DateOnly on) => State switch
    {
        LoanState.Draft => WithState(new LoanState.Active(on)),
        LoanState.Active => Refuse("Active"),
        LoanState.Delinquent => Refuse("Active"),
        LoanState.PaidInFull => Refuse("Active"),
        LoanState.Closed => Refuse("Active"),
        _ => throw new UnreachableException(),
    };

    public Loan MarkDelinquent(DateOnly on, int daysPastDue) => State switch
    {
        LoanState.Active => WithState(new LoanState.Delinquent(on, daysPastDue)),
        LoanState.Draft => Refuse("Delinquent"),
        LoanState.Delinquent => Refuse("Delinquent"),
        LoanState.PaidInFull => Refuse("Delinquent"),
        LoanState.Closed => Refuse("Delinquent"),
        _ => throw new UnreachableException(),
    };

    public Loan Cure(DateOnly on) => State switch
    {
        LoanState.Delinquent => WithState(new LoanState.Active(on)),
        LoanState.Draft => Refuse("Active"),
        LoanState.Active => Refuse("Active"),
        LoanState.PaidInFull => Refuse("Active"),
        LoanState.Closed => Refuse("Active"),
        _ => throw new UnreachableException(),
    };

    public Loan ApplyPayment(Money amount, DateOnly on) => State switch
    {
        LoanState.Active => Pay(amount, on),
        LoanState.Delinquent => Pay(amount, on),
        LoanState.Draft => Refuse("PaidInFull"),
        LoanState.PaidInFull => Refuse("PaidInFull"),
        LoanState.Closed => Refuse("PaidInFull"),
        _ => throw new UnreachableException(),
    };

    public Loan Close(DateOnly on) => State switch
    {
        LoanState.PaidInFull => WithState(new LoanState.Closed(on)),
        LoanState.Draft => Refuse("Closed"),
        LoanState.Active => Refuse("Closed"),
        LoanState.Delinquent => Refuse("Closed"),
        LoanState.Closed => Refuse("Closed"),
        _ => throw new UnreachableException(),
    };

    public override bool Equals(object? obj) =>
        ReferenceEquals(this, obj) || (obj is Loan other && Id.Equals(other.Id));

    public override int GetHashCode() => Id.GetHashCode();

    private Loan Pay(Money amount, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(amount);
        if (!amount.IsPositive)
        {
            throw new InvalidAmount("Payment must be positive");
        }

        var remaining = OutstandingBalance.Minus(amount);
        if (remaining.Amount < 0)
        {
            throw new InvalidAmount("Payment exceeds the outstanding balance");
        }

        LoanState next = remaining.Amount == 0 ? new LoanState.PaidInFull(on) : State;
        return new Loan(Id, Borrower, Principal, remaining, next);
    }

    private Loan WithState(LoanState next) => new(Id, Borrower, Principal, OutstandingBalance, next);

    private Loan Refuse(string to) => throw new IllegalTransition(State.GetType().Name, to);
}
