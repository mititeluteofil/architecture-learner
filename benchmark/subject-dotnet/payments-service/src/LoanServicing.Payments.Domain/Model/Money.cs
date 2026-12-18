using System.Globalization;
using LoanServicing.Payments.Domain.Error;

namespace LoanServicing.Payments.Domain.Model;

/// <summary>An amount in a currency. Like the loan domain's Money it never rounds: too many decimals is rejected.</summary>
public sealed record Money
{
    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var normalised = Normalise(amount);
        var fractionDigits = currency.DefaultFractionDigits;
        if (Scale(normalised) > fractionDigits)
        {
            throw new InvalidPayment(string.Create(CultureInfo.InvariantCulture,
                $"Amount {amount} has more than {fractionDigits} decimals for {currency.Code}"));
        }

        Amount = normalised;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public bool IsPositive => Amount > 0;

    public bool IsZero => Amount == 0;

    public static Money Zero(Currency currency) => new(0m, currency);

    public Money Minus(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!Currency.Equals(other.Currency))
        {
            throw new InvalidPayment($"Currency mismatch: {Currency} vs {other.Currency}");
        }

        return new Money(Amount - other.Amount, Currency);
    }

    // Strips trailing zeros (dividing by 1.000... rescales to the minimum) and maps negative zero to zero.
    private static decimal Normalise(decimal amount) =>
        amount == 0m ? 0m : amount / 1.0000000000000000000000000000m;

    private static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0xFF;
}
