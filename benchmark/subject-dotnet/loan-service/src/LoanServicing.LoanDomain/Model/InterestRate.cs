using System.Globalization;

namespace LoanServicing.LoanDomain.Model;

/// <summary>
/// Nominal annual interest rate in percent, 0 to 100 inclusive. Like a Java BigDecimal, 12 and 12.0 are different
/// rates: equality includes the scale.
/// </summary>
public sealed record InterestRate : IEquatable<InterestRate>
{
    private static readonly BigDecimal MonthsTimes100 = BigDecimal.FromInt(1200);

    public InterestRate(decimal annualPercent)
    {
        if (annualPercent < 0m || annualPercent > 100m)
        {
            throw new ArgumentException("Interest rate must be between 0 and 100 but was " + Money.Text(annualPercent));
        }

        AnnualPercent = annualPercent;
    }

    public decimal AnnualPercent { get; }

    public static InterestRate OfPercent(string percent)
    {
        ArgumentNullException.ThrowIfNull(percent);
        return new InterestRate(decimal.Parse(percent, NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    public bool Equals(InterestRate? other) =>
        other is not null && AnnualPercent == other.AnnualPercent && AnnualPercent.Scale == other.AnnualPercent.Scale;

    public override int GetHashCode() => HashCode.Combine(AnnualPercent, AnnualPercent.Scale);

    public override string ToString() => "InterestRate[annualPercent=" + Money.Text(AnnualPercent) + "]";

    /// <summary>Monthly rate as a fraction (12% a year is 0.01), rounded to <paramref name="precision"/> digits.</summary>
    internal BigDecimal Monthly(int precision) => BigDecimal.FromDecimal(AnnualPercent).Divide(MonthsTimes100, precision);
}
