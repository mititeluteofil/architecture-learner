using System.Globalization;
using System.Numerics;
using LoanServicing.PaymentsDomain.Error;

namespace LoanServicing.PaymentsDomain.Model;

/// <summary>
/// Non-negative amount in one currency, never rounded: more decimals than the currency has is refused. Payments does
/// no conversion; allocation, and with it any conversion, is the loan's business (ADR-0026). The amount always has
/// the currency's scale.
/// </summary>
public sealed record Money : IComparable<Money>
{
    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (amount < 0)
        {
            throw new InvalidPayment("Amount must not be negative: " + Text(amount));
        }

        int digits = Math.Max(currency.DefaultFractionDigits, 0);
        if (StrippedScale(amount) > digits)
        {
            throw new InvalidPayment("Amount " + Text(amount) + " has more than " + digits + " decimals for "
                + currency.CurrencyCode);
        }

        Amount = WithScale(amount, digits);
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public static Money Zero(Currency currency) => new(0m, currency);

    public Money Plus(Money other)
    {
        RequireSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    public Money Minus(Money other)
    {
        RequireSameCurrency(other);
        return new Money(Amount - other.Amount, Currency);
    }

    public bool IsZero() => Amount == 0m;

    public bool IsPositive() => Amount > 0m;

    public int CompareTo(Money? other)
    {
        RequireSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    public override string ToString() => "Money[amount=" + Text(Amount) + ", currency=" + Currency + "]";

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static (BigInteger Unscaled, int Scale) Decompose(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        BigInteger magnitude = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        return (magnitude, (bits[3] >> 16) & 0xFF);
    }

    /// <summary>Scale after removing trailing zeros (zero has scale 0).</summary>
    private static int StrippedScale(decimal value)
    {
        (BigInteger unscaled, int scale) = Decompose(value);
        if (unscaled.IsZero)
        {
            return 0;
        }

        while (scale > 0 && (unscaled % 10).IsZero)
        {
            unscaled /= 10;
            scale--;
        }

        return scale;
    }

    /// <summary>The same value with exactly <paramref name="digits"/> decimals; the caller made sure nothing is lost.</summary>
    private static decimal WithScale(decimal value, int digits)
    {
        (BigInteger unscaled, int scale) = Decompose(value);
        BigInteger scaled = scale <= digits
            ? unscaled * BigInteger.Pow(10, digits - scale)
            : unscaled / BigInteger.Pow(10, scale - digits);
        return new decimal(
            (int)(uint)(scaled & uint.MaxValue),
            (int)(uint)((scaled >> 32) & uint.MaxValue),
            (int)(uint)((scaled >> 64) & uint.MaxValue),
            false,
            (byte)digits);
    }

    private void RequireSameCurrency([System.Diagnostics.CodeAnalysis.NotNull] Money? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!Currency.Equals(other.Currency))
        {
            throw new InvalidPayment(Currency.CurrencyCode + " vs " + other.Currency.CurrencyCode);
        }
    }
}
