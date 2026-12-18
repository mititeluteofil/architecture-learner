using System.Globalization;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Error;
using LoanServicing.PaymentsDomain.Model;
using Dto = LoanServicing.PaymentsAdapterWeb.Generated;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>DTO to domain and back. Generated DTOs stop here and never enter the application layer (ADR-0013).</summary>
internal static class PaymentMapper
{
    /// <summary>The most significant digits a <see cref="decimal"/> holds.</summary>
    private const int DecimalDigits = 28;

    /// <summary>
    /// An unknown currency code is an <see cref="ArgumentException"/> (400); a bad amount is 422 from the domain. The
    /// contract allows 33 digits and a <see cref="decimal"/> holds 28: trailing zeros of the fraction are dropped, and
    /// an amount that still does not fit has more decimals than any currency, which is refused. Nothing is rounded.
    /// </summary>
    internal static Money ToMoney(Dto.Money dto)
    {
        string text = dto.Amount!;
        Currency currency = CurrencyOf(dto.Currency!);
        return new Money(ToDecimal(text, currency), currency);
    }

    internal static Dto.Money ToDto(Money money) => new()
    {
        Amount = money.Amount.ToString(CultureInfo.InvariantCulture),
        Currency = money.Currency.CurrencyCode,
    };

    internal static Dto.Payment ToDto(IGetPayment.View view)
    {
        Payment payment = view.Payment;
        return new Dto.Payment
        {
            Id = payment.Id.Value,
            LoanId = payment.LoanId.Value,
            Amount = ToDto(payment.Amount),
            ReceivedOn = payment.ReceivedOn,
            Status = Enum.Parse<Dto.PaymentStatus>(view.Status.ToString()),
            Applied = payment.Applied is null ? null : ToDto(payment.Applied),
            Refunded = view.Refunded is null ? null : ToDto(view.Refunded),
            RejectionReason = payment.Rejection is null
                ? null
                : Enum.Parse<Dto.PaymentRejectionReason>(payment.Rejection.Value.ToString()),
        };
    }

    private static Currency CurrencyOf(string code)
    {
        try
        {
            return Currency.GetInstance(code);
        }
        catch (ArgumentException)
        {
            // Java's Currency.getInstance fails without a message, so the problem has no detail.
            throw new NoDetailArgumentException();
        }
    }

    private static decimal ToDecimal(string text, Currency currency)
    {
        if (decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value))
        {
            return value;
        }

        // More than 28 digits: drop the trailing zeros of the fraction, as BigDecimal keeps no more than needed.
        string shown = text;
        int point = text.IndexOf('.');
        if (point >= 0)
        {
            string trimmed = text.TrimEnd('0');
            if (decimal.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
        }

        if (text.StartsWith('-'))
        {
            throw new InvalidPayment("Amount must not be negative: " + shown);
        }

        int digits = Math.Max(currency.DefaultFractionDigits, 0);
        throw new InvalidPayment("Amount " + shown + " has more than " + digits + " decimals for " + currency.CurrencyCode);
    }
}
