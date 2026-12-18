using System.Globalization;
using LoanServicing.PaymentsService.Domain.Error;

namespace LoanServicing.PaymentsService.Domain.Model;

/// <summary>
/// Amount in a currency. Never rounds: more decimals than the currency allows is rejected, fewer is padded
/// (10.1 equals 10.10). Payments never converts currencies; that is the loan's business (ADR-0001).
/// </summary>
public sealed record Money : IComparable<Money>
{
    public decimal Amount { get; }

    public Currency Currency { get; }

    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var digits = Math.Max(currency.DefaultFractionDigits, 0);
        if (decimal.Round(amount, digits, MidpointRounding.ToZero) != amount)
        {
            throw new InvalidPayment(
                $"Amount {amount.ToString(CultureInfo.InvariantCulture)} has more than {digits} decimals for {currency}");
        }

        Amount = decimal.Round(amount, digits) + new decimal(0, 0, 0, false, (byte)digits);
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

    public bool IsPositive => Amount > 0m;

    public bool IsZero => Amount == 0m;

    public int CompareTo(Money? other)
    {
        RequireSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    public override string ToString() => $"{Amount.ToString(CultureInfo.InvariantCulture)} {Currency.Code}";

    private void RequireSameCurrency([System.Diagnostics.CodeAnalysis.NotNull] Money? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!Currency.Equals(other.Currency))
        {
            throw new InvalidPayment($"Currency mismatch: {Currency} and {other.Currency}");
        }
    }
}
