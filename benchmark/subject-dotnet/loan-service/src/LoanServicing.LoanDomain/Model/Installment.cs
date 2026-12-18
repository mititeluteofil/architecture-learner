namespace LoanServicing.LoanDomain.Model;

/// <summary>One scheduled repayment. Immutable; paying returns a new instance.</summary>
public sealed record Installment
{
    public Installment(int number, DateOnly dueDate, Money principalDue, Money interestDue, Money principalPaid, Money interestPaid)
    {
        ArgumentNullException.ThrowIfNull(principalDue);
        ArgumentNullException.ThrowIfNull(interestDue);
        ArgumentNullException.ThrowIfNull(principalPaid);
        ArgumentNullException.ThrowIfNull(interestPaid);
        if (number < 1)
        {
            throw new ArgumentException("Installment number must be at least 1");
        }

        if (principalPaid.CompareTo(principalDue) > 0 || interestPaid.CompareTo(interestDue) > 0)
        {
            throw new ArgumentException("Installment " + number + " is paid beyond what is due");
        }

        Number = number;
        DueDate = dueDate;
        PrincipalDue = principalDue;
        InterestDue = interestDue;
        PrincipalPaid = principalPaid;
        InterestPaid = interestPaid;
    }

    public int Number { get; }

    public DateOnly DueDate { get; }

    public Money PrincipalDue { get; }

    public Money InterestDue { get; }

    public Money PrincipalPaid { get; }

    public Money InterestPaid { get; }

    public static Installment Scheduled(int number, DateOnly dueDate, Money principalDue, Money interestDue)
    {
        ArgumentNullException.ThrowIfNull(principalDue);
        Money zero = Money.Zero(principalDue.Currency);
        return new Installment(number, dueDate, principalDue, interestDue, zero, zero);
    }

    public bool IsSettled() => PrincipalPaid.CompareTo(PrincipalDue) >= 0 && InterestPaid.CompareTo(InterestDue) >= 0;

    public Money PrincipalOutstanding() => PrincipalDue.Minus(PrincipalPaid);

    public Money InterestOutstanding() => InterestDue.Minus(InterestPaid);

    public Installment Pay(Money interest, Money principal) =>
        new(Number, DueDate, PrincipalDue, InterestDue, PrincipalPaid.Plus(principal), InterestPaid.Plus(interest));

    public override string ToString() =>
        "Installment[number=" + Number + ", dueDate=" + LoanState.Iso(DueDate) + ", principalDue=" + PrincipalDue
        + ", interestDue=" + InterestDue + ", principalPaid=" + PrincipalPaid + ", interestPaid=" + InterestPaid + "]";
}
