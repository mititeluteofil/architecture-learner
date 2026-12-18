namespace LoanServicing.Loans.Domain.Model;

public sealed record Installment
{
    public Installment(int number, DateOnly dueDate, Money principalDue, Money interestDue,
        Money principalPaid, Money interestPaid)
    {
        ArgumentNullException.ThrowIfNull(principalDue);
        ArgumentNullException.ThrowIfNull(interestDue);
        ArgumentNullException.ThrowIfNull(principalPaid);
        ArgumentNullException.ThrowIfNull(interestPaid);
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

    public bool IsSettled => !PrincipalOutstanding.IsPositive && !InterestOutstanding.IsPositive;

    public Money PrincipalOutstanding => PrincipalDue.Minus(PrincipalPaid);

    public Money InterestOutstanding => InterestDue.Minus(InterestPaid);

    public static Installment Due(int number, DateOnly dueDate, Money principalDue, Money interestDue)
    {
        ArgumentNullException.ThrowIfNull(principalDue);
        var zero = Money.Zero(principalDue.Currency);
        return new Installment(number, dueDate, principalDue, interestDue, zero, zero);
    }

    internal Installment WithPayment(Money interest, Money principal) =>
        new(Number, DueDate, PrincipalDue, InterestDue, PrincipalPaid.Plus(principal), InterestPaid.Plus(interest));
}
