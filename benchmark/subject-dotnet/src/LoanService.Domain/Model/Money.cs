using System.Globalization;
using LoanServicing.LoanService.Domain.Error;

namespace LoanServicing.LoanService.Domain.Model;

/// <summary>
/// Amount in a currency. Never rounds on construction: an amount with more decimals than the
/// currency allows is rejected, one with fewer is padded (so 10.1 equals 10.10). Only
/// <see cref="Times"/> rounds, with the mode the caller passes in (ADR-0004). May be negative;
/// <c>Loan</c> enforces the positive-amount rules.
/// </summary>
public sealed record Money : IComparable<Money>
{
    public decimal Amount { get; }

    public Currency Currency { get; }

    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var digits = FractionDigits(currency);
        if (decimal.Round(amount, digits, MidpointRounding.ToZero) != amount)
        {
            throw new InvalidAmount(
                $"Amount {amount.ToString(CultureInfo.InvariantCulture)} has more than {digits} decimals for {currency}");
        }

        Amount = SetScale(amount, digits);
        Currency = currency;
    }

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

    public Money Times(decimal factor, MidpointRounding mode)
    {
        var digits = FractionDigits(Currency);
        return new Money(SetScale(decimal.Round(Amount * factor, digits, mode), digits), Currency);
    }

    public bool IsPositive => Amount > 0m;

    public bool IsZero => Amount == 0m;

    public bool IsNegative => Amount < 0m;

    public int CompareTo(Money? other)
    {
        RequireSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    public override string ToString() => $"{Currency.Code} {Amount.ToString(CultureInfo.InvariantCulture)}";

    private void RequireSameCurrency([System.Diagnostics.CodeAnalysis.NotNull] Money? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!Currency.Equals(other.Currency))
        {
            throw new CurrencyMismatch(Currency, other.Currency);
        }
    }

    private static int FractionDigits(Currency currency)
    {
        var digits = currency.DefaultFractionDigits;
        if (digits < 0)
        {
            throw new InvalidAmount($"Currency {currency} has no default fraction digits");
        }

        return digits;
    }

    // Normalises the scale to exactly `digits`: Round drops extra trailing zeros, adding a zero
    // of scale `digits` pads (addition keeps the larger scale).
    private static decimal SetScale(decimal value, int digits) =>
        decimal.Round(value, digits) + new decimal(0, 0, 0, false, (byte)digits);
}
