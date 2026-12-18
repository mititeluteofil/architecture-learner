using LoanServicing.Loans.Domain.Service;

namespace LoanServicing.Loans.Domain.Model;

public sealed record RepaymentSchedule
{
    public RepaymentSchedule(IReadOnlyList<Installment> installments)
    {
        ArgumentNullException.ThrowIfNull(installments);
        var copy = installments.ToArray();
        if (copy.Length == 0)
        {
            throw new ArgumentException("A schedule needs at least one installment", nameof(installments));
        }

        Installments = copy;
    }

    public IReadOnlyList<Installment> Installments { get; }

    public static RepaymentSchedule Annuity(Money principal, InterestRate rate, Term term, DateOnly firstDue) =>
        ScheduleCalculator.Annuity(principal, rate, term, firstDue);

    public Money OutstandingPrincipal()
    {
        var total = Money.Zero(Installments[0].PrincipalDue.Currency);
        foreach (var installment in Installments)
        {
            total = total.Plus(installment.PrincipalOutstanding);
        }

        return total;
    }

    public Installment? OldestUnsettled() => Installments.FirstOrDefault(i => !i.IsSettled);

    public bool Equals(RepaymentSchedule? other) => other is not null && Installments.SequenceEqual(other.Installments);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var installment in Installments)
        {
            hash.Add(installment);
        }

        return hash.ToHashCode();
    }
}
