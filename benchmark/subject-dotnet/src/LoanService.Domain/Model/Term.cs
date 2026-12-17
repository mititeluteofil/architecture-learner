namespace LoanServicing.LoanService.Domain.Model;

/// <summary>Loan term in months, from 1 to 360 inclusive.</summary>
public sealed record Term
{
    public const int MaxMonths = 360;

    public int Months { get; }

    public Term(int months)
    {
        if (months < 1 || months > MaxMonths)
        {
            throw new ArgumentOutOfRangeException(
                nameof(months), months, $"Term must be between 1 and {MaxMonths} months but was {months}");
        }

        Months = months;
    }
}
