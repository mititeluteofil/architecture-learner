using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanDomain.Model;

/// <summary>Installments of a loan, oldest first (ADR-0009).</summary>
public sealed record RepaymentSchedule : IEquatable<RepaymentSchedule>
{
    public RepaymentSchedule(IReadOnlyList<Installment> installments)
    {
        Installments = ValueList.Copy(installments);
        if (Installments.Count == 0)
        {
            throw new ArgumentException("A schedule needs at least one installment");
        }
    }

    public IReadOnlyList<Installment> Installments { get; }

    public static RepaymentSchedule Annuity(Money principal, InterestRate rate, Term term, DateOnly firstDue) =>
        ScheduleCalculator.Annuity(principal, rate, term, firstDue);

    public Money OutstandingPrincipal()
    {
        Money total = Money.Zero(Currency);
        foreach (Installment i in Installments)
        {
            total = total.Plus(i.PrincipalOutstanding());
        }

        return total;
    }

    /// <summary>Principal plus interest still to be paid.</summary>
    public Money TotalOutstanding()
    {
        Money total = OutstandingPrincipal();
        foreach (Installment i in Installments)
        {
            total = total.Plus(i.InterestOutstanding());
        }

        return total;
    }

    public Installment? OldestUnsettled() => Installments.FirstOrDefault(i => !i.IsSettled());

    public bool IsSettled() => OldestUnsettled() is null;

    public bool Equals(RepaymentSchedule? other) => other is not null && ValueList.SameElements(Installments, other.Installments);

    public override int GetHashCode() => ValueList.Hash(Installments);

    public override string ToString() => "RepaymentSchedule[installments=" + ValueList.Text(Installments) + "]";

    private Currency Currency => Installments[0].PrincipalDue.Currency;
}
