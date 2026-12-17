namespace LoanServicing.LoanService.Domain.Model;

/// <summary>One scheduled repayment: what is due and what has been paid so far, split in principal and interest.</summary>
public sealed record Installment
{
    public int Number { get; }

    public DateOnly DueDate { get; }

    public Money PrincipalDue { get; }

    public Money InterestDue { get; }

    public Money PrincipalPaid { get; }

    public Money InterestPaid { get; }

    public Installment(
        int number, DateOnly dueDate, Money principalDue, Money interestDue, Money principalPaid, Money interestPaid)
    {
        if (number < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(number), number, $"Installment number must be at least 1 but was {number}");
        }

        ArgumentNullException.ThrowIfNull(principalDue);
        ArgumentNullException.ThrowIfNull(interestDue);
        ArgumentNullException.ThrowIfNull(principalPaid);
        ArgumentNullException.ThrowIfNull(interestPaid);
        // CompareTo rejects any other currency with CurrencyMismatch
        RequireWithin(principalPaid, principalDue, "principal");
        RequireWithin(interestPaid, interestDue, "interest");
        if (principalDue.IsNegative || interestDue.IsNegative)
        {
            throw new ArgumentException("Amounts due must not be negative");
        }

        Number = number;
        DueDate = dueDate;
        PrincipalDue = principalDue;
        InterestDue = interestDue;
        PrincipalPaid = principalPaid;
        InterestPaid = interestPaid;
    }

    public static Installment Due(int number, DateOnly dueDate, Money principalDue, Money interestDue)
    {
        ArgumentNullException.ThrowIfNull(principalDue);
        var zero = Money.Zero(principalDue.Currency);
        return new Installment(number, dueDate, principalDue, interestDue, zero, zero);
    }

    public bool IsSettled => PrincipalPaid.CompareTo(PrincipalDue) == 0 && InterestPaid.CompareTo(InterestDue) == 0;

    public Money PrincipalOutstanding => PrincipalDue.Minus(PrincipalPaid);

    public Money InterestOutstanding => InterestDue.Minus(InterestPaid);

    internal Installment WithPayment(Money interest, Money principal) =>
        new(Number, DueDate, PrincipalDue, InterestDue, PrincipalPaid.Plus(principal), InterestPaid.Plus(interest));

    private static void RequireWithin(Money paid, Money due, string what)
    {
        if (paid.IsNegative || paid.CompareTo(due) > 0)
        {
            throw new ArgumentException($"Invalid {what} amounts: {paid} against {due}");
        }
    }
}
