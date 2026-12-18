namespace LoanServicing.LoanService.Domain.Model;

/// <summary>
/// Nominal annual interest rate in percent, from 0 to 100 inclusive. Equality is scale-sensitive
/// like <c>BigDecimal.equals</c>: 5 and 5.00 are different rates.
/// </summary>
public sealed record InterestRate : IEquatable<InterestRate>
{
    private const decimal Max = 100m;

    public decimal AnnualPercent { get; }

    public InterestRate(decimal annualPercent)
    {
        if (annualPercent < 0m || annualPercent > Max)
        {
            throw new ArgumentOutOfRangeException(
                nameof(annualPercent), annualPercent, $"Interest rate must be between 0 and 100 but was {annualPercent}");
        }

        AnnualPercent = annualPercent;
    }

    public bool Equals(InterestRate? other) =>
        other is not null && AnnualPercent == other.AnnualPercent && AnnualPercent.Scale == other.AnnualPercent.Scale;

    public override int GetHashCode() => HashCode.Combine(AnnualPercent, AnnualPercent.Scale);
}
