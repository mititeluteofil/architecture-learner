using System.Globalization;

namespace LoanServicing.Loans.Domain.Model;

/// <summary>Nominal annual interest rate in percent, 0 to 100 inclusive.</summary>
public sealed record InterestRate
{
    public InterestRate(decimal annualPercent)
    {
        if (annualPercent < 0m || annualPercent > 100m)
        {
            throw new ArgumentOutOfRangeException(nameof(annualPercent), annualPercent,
                string.Create(CultureInfo.InvariantCulture,
                    $"Interest rate must be between 0 and 100 percent, got {annualPercent}"));
        }

        AnnualPercent = annualPercent;
    }

    public decimal AnnualPercent { get; }
}
