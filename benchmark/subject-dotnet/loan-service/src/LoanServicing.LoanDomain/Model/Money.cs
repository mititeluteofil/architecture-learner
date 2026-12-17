using System.Globalization;
using LoanServicing.LoanDomain.Error;

namespace LoanServicing.LoanDomain.Model;

/// <summary>Non-negative monetary value. Never rounds silently; only <see cref="Times"/> rounds (ADR-0004).</summary>
public sealed record Money : IComparable<Money>
{
    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (amount < 0)
        {
            throw new InvalidAmount("Amount must not be negative: " + Text(amount));
        }

        int digits = DigitsOf(currency);
        if (amount.Scale == digits)
        {
            Amount = amount;
            Currency = currency;
            return;
        }

        if (ExactDecimal.StrippedScale(amount) > digits)
        {
            throw new InvalidAmount("Amount " + Text(amount) + " has more than " + digits
                + " decimals for " + currency.CurrencyCode);
        }

        Amount = ExactDecimal.SetScale(amount, digits, RoundingMode.Unnecessary);
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public static Money Zero(Currency currency) => new(0m, currency);

    public Money Plus(Money other)
    {
        RequireSameCurrency(other);
        return new Money(ExactDecimal.Add(Amount, other.Amount), Currency);
    }

    public Money Minus(Money other)
    {
        RequireSameCurrency(other);
        return new Money(Amount - other.Amount, Currency);
    }

    public Money Times(decimal factor, RoundingMode mode)
    {
        return new Money(ExactDecimal.Times(Amount, factor, DigitsOf(Currency), mode), Currency);
    }

    /// <summary>Converts at <paramref name="rate"/> (target units per source unit), rounding to the target's minor unit (ADR-0001).</summary>
    public Money ConvertTo(Currency target, decimal rate, RoundingMode mode)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (rate <= 0m)
        {
            throw new InvalidAmount("Exchange rate must be positive: " + Text(rate));
        }

        return new Money(ExactDecimal.Times(Amount, rate, DigitsOf(target), mode), target);
    }

    /// <summary>Like <see cref="Times(decimal, RoundingMode)"/> with a factor that has more digits than a decimal holds.</summary>
    internal Money Times(BigDecimal factor, RoundingMode mode)
    {
        BigDecimal product = BigDecimal.FromDecimal(Amount).Multiply(factor);
        return new Money(product.SetScale(DigitsOf(Currency), mode).ToDecimal(), Currency);
    }

    public bool IsZero() => Amount == 0m;

    public bool IsPositive() => Amount > 0m;

    public int CompareTo(Money? other)
    {
        RequireSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    public override string ToString() => "Money[amount=" + Text(Amount) + ", currency=" + Currency + "]";

    internal static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static int DigitsOf(Currency currency) => Math.Max(currency.DefaultFractionDigits, 0);

    private void RequireSameCurrency([System.Diagnostics.CodeAnalysis.NotNull] Money? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!Currency.Equals(other.Currency))
        {
            throw new CurrencyMismatch(Currency.CurrencyCode + " vs " + other.Currency.CurrencyCode);
        }
    }
}
