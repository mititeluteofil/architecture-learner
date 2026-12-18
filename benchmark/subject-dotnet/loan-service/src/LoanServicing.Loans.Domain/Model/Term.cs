namespace LoanServicing.Loans.Domain.Model;

/// <summary>Loan term in months, 1 to 360.</summary>
public sealed record Term
{
    public Term(int months)
    {
        if (months < 1 || months > 360)
        {
            throw new ArgumentOutOfRangeException(nameof(months), months,
                $"Term must be between 1 and 360 months, got {months}");
        }

        Months = months;
    }

    public int Months { get; }
}
