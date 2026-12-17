using System.Diagnostics;
using System.Globalization;
using LoanServicing.LoanService.Domain.Error;
using DraftState = LoanServicing.LoanService.Domain.Model.Draft;

namespace LoanServicing.LoanService.Domain.Model;

/// <summary>
/// Loan aggregate: immutable, equal by id only (ADR-0005). Every command is one switch
/// expression over <see cref="LoanState"/> (ADR-0006), following the ADR-0003 table plus cure
/// (Delinquent to Active). C# cannot prove the switch exhaustive, hence the final discard arm.
/// </summary>
public sealed class Loan : IEquatable<Loan>
{
    public LoanId Id { get; }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public Money Outstanding { get; }

    public LoanState State { get; }

    private Loan(LoanId id, BorrowerId borrower, Money principal, Money outstanding, LoanState state)
    {
        Id = id;
        Borrower = borrower;
        Principal = principal;
        Outstanding = outstanding;
        State = state;
    }

    public static Loan Draft(LoanId id, BorrowerId borrower, Money principal)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(borrower);
        ArgumentNullException.ThrowIfNull(principal);
        if (!principal.IsPositive)
        {
            throw new InvalidAmount($"Principal must be positive but was {principal}");
        }

        return new Loan(id, borrower, principal, principal, new DraftState());
    }

    public Loan Activate(DateOnly on) => State switch
    {
        DraftState => WithState(new Active(on)),
        Active => throw Illegal("Active"),
        Delinquent => throw Illegal("Active"),
        PaidInFull => throw Illegal("Active"),
        Closed => throw Illegal("Active"),
        _ => throw new UnreachableException(),
    };

    public Loan ApplyPayment(Money amount, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(amount);
        if (!amount.IsPositive)
        {
            throw new InvalidAmount($"Payment must be positive but was {amount}");
        }

        return State switch
        {
            DraftState => throw Illegal("PaidInFull"),
            Active a => ReduceBalance(amount, on, a.Since),
            Delinquent d => ReduceBalance(amount, on, d.Since),
            PaidInFull => throw Illegal("PaidInFull"),
            Closed => throw Illegal("PaidInFull"),
            _ => throw new UnreachableException(),
        };
    }

    public Loan MarkDelinquent(DateOnly on, int daysPastDue)
    {
        if (daysPastDue < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(daysPastDue), daysPastDue, $"daysPastDue must be at least 1 but was {daysPastDue}");
        }

        return State switch
        {
            DraftState => throw Illegal("Delinquent"),
            Active a => NotBefore(on, a.Since).WithState(new Delinquent(on, daysPastDue)),
            Delinquent => throw Illegal("Delinquent"),
            PaidInFull => throw Illegal("Delinquent"),
            Closed => throw Illegal("Delinquent"),
            _ => throw new UnreachableException(),
        };
    }

    public Loan Cure(DateOnly on) => State switch
    {
        DraftState => throw Illegal("Active"),
        Active => throw Illegal("Active"),
        Delinquent d => NotBefore(on, d.Since).WithState(new Active(on)),
        PaidInFull => throw Illegal("Active"),
        Closed => throw Illegal("Active"),
        _ => throw new UnreachableException(),
    };

    public Loan Close(DateOnly on) => State switch
    {
        DraftState => throw Illegal("Closed"),
        Active => throw Illegal("Closed"),
        Delinquent => throw Illegal("Closed"),
        PaidInFull p => NotBefore(on, p.On).WithState(new Closed(on)),
        Closed => throw Illegal("Closed"),
        _ => throw new UnreachableException(),
    };

    private Loan ReduceBalance(Money amount, DateOnly on, DateOnly since)
    {
        RequireNotBefore(on, since);
        if (amount.CompareTo(Outstanding) > 0) // also rejects a different currency
        {
            throw new InvalidAmount($"Payment {amount} exceeds outstanding {Outstanding}");
        }

        var remaining = Outstanding.Minus(amount);
        LoanState next = remaining.IsZero ? new PaidInFull(on) : State;
        return new Loan(Id, Borrower, Principal, remaining, next);
    }

    private Loan NotBefore(DateOnly on, DateOnly since)
    {
        RequireNotBefore(on, since);
        return this;
    }

    private Loan WithState(LoanState next) => new(Id, Borrower, Principal, Outstanding, next);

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
