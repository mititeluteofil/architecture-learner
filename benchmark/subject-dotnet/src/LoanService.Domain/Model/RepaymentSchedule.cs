using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Model;

/// <summary>Ordered installments of a loan, oldest first. Immutable; payments produce a new schedule.</summary>
public sealed record RepaymentSchedule
{
    public IReadOnlyList<Installment> Installments { get; }

    public RepaymentSchedule(IReadOnlyList<Installment> installments)
    {
        ArgumentNullException.ThrowIfNull(installments);
        var copy = Array.AsReadOnly(installments.ToArray());
        if (copy.Count == 0)
        {
            throw new ArgumentException("A schedule needs at least one installment", nameof(installments));
        }

        var currency = copy[0].PrincipalDue.Currency;
        foreach (var i in copy)
        {
            if (!i.PrincipalDue.Currency.Equals(currency))
            {
                throw new CurrencyMismatch(currency, i.PrincipalDue.Currency);
            }
        }

        Installments = copy;
    }

    public static RepaymentSchedule Annuity(Money principal, InterestRate rate, Term term, DateOnly firstDue) =>
        new(ScheduleCalculator.Annuity(principal, rate, term, firstDue));

    public Money OutstandingPrincipal
    {
        get
        {
            var total = Money.Zero(Currency);
            foreach (var i in Installments)
            {
                total = total.Plus(i.PrincipalOutstanding);
            }

            return total;
        }
    }

    public Installment? OldestUnsettled() => Installments.FirstOrDefault(i => !i.IsSettled);

    /// <summary>Days between the oldest unsettled installment's due date and <paramref name="today"/>; 0 if none is overdue.</summary>
    public int DaysPastDue(DateOnly today)
    {
        var oldest = OldestUnsettled();
        return oldest is null ? 0 : Math.Max(0, today.DayNumber - oldest.DueDate.DayNumber);
    }

    public Currency Currency => Installments[0].PrincipalDue.Currency;

    public bool Equals(RepaymentSchedule? other) => other is not null && Installments.SequenceEqual(other.Installments);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var i in Installments)
        {
            hash.Add(i);
        }

        return hash.ToHashCode();
    }

    /// <summary>Result of <see cref="Allocate"/>: the new schedule, what went where, and what was left over.</summary>
    internal sealed record Allocated(RepaymentSchedule Schedule, IReadOnlyList<InstallmentAllocation> Lines, Money Excess);

    /// <summary>ADR-0026 waterfall: oldest unsettled installment first, interest then principal. Pure.</summary>
    internal Allocated Allocate(Money amount)
    {
        if (!amount.Currency.Equals(Currency))
        {
            throw new CurrencyMismatch(Currency, amount.Currency);
        }

        var remaining = amount;
        var updated = new List<Installment>();
        var lines = new List<InstallmentAllocation>();
        foreach (var i in Installments)
        {
            if (remaining.IsZero || i.IsSettled)
            {
                updated.Add(i);
                continue;
            }

            var interest = Min(remaining, i.InterestOutstanding);
            remaining = remaining.Minus(interest);
            var principal = Min(remaining, i.PrincipalOutstanding);
            remaining = remaining.Minus(principal);
            updated.Add(i.WithPayment(interest, principal));
            if (!interest.IsZero || !principal.IsZero)
            {
                lines.Add(new InstallmentAllocation(i.Number, interest, principal));
            }
        }

        return new Allocated(new RepaymentSchedule(updated), lines, remaining);
    }

    private static Money Min(Money a, Money b) => a.CompareTo(b) <= 0 ? a : b;
}
