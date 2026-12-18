using System.Globalization;
using LoanServicing.Loans.Domain.Error;

namespace LoanServicing.Loans.Domain.Model;

/// <summary>Amount in a currency. Never rounds on construction (ADR-0004); only Times rounds.</summary>
public sealed record Money
{
    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var normalised = Normalise(amount);
        var fractionDigits = currency.DefaultFractionDigits;
        if (Scale(normalised) > fractionDigits)
        {
            throw new InvalidAmount(string.Create(CultureInfo.InvariantCulture,
                $"Amount {amount} has more than {fractionDigits} decimals for {currency.Code}"));
        }

        Amount = normalised;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public bool IsPositive => Amount > 0;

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

    public Money Times(decimal factor, MidpointRounding mode) =>
        new(decimal.Round(Amount * factor, Math.Max(Currency.DefaultFractionDigits, 0), mode), Currency);

    private void RequireSameCurrency(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!Currency.Equals(other.Currency))
        {
            throw new CurrencyMismatch(Currency.Code, other.Currency.Code);
        }
    }

    // Strips trailing zeros (dividing by 1.000... rescales to the minimum) and maps negative zero to zero.
    private static decimal Normalise(decimal amount) =>
        amount == 0m ? 0m : amount / 1.0000000000000000000000000000m;

    private static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0xFF;
}
