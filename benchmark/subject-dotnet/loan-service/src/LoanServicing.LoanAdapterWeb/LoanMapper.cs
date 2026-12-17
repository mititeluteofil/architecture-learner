using System.Globalization;
using System.Numerics;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;
using Dto = LoanServicing.LoanAdapterWeb.Generated;

namespace LoanServicing.LoanAdapterWeb;

/// <summary>DTO to domain and back. Generated DTOs stop here and never enter the application layer (ADR-0013).</summary>
internal static class LoanMapper
{
    /// <summary>The most significant digits a <see cref="decimal"/> holds.</summary>
    private const int DecimalDigits = 28;

    /// <summary>A non-v7 id is rejected by <see cref="LoanId"/> with an <see cref="ArgumentException"/> (mapped to 400).</summary>
    internal static LoanId LoanId(Guid id) => new(id);

    internal static IOriginateLoan.Command ToCommand(Dto.OriginateLoanRequest request) =>
        new(
            new BorrowerId(request.BorrowerId!.Value),
            ToMoney(request.Principal!),
            new InterestRate(decimal.Parse(request.AnnualInterestRatePercent!, NumberStyles.Number, CultureInfo.InvariantCulture)),
            new Term(request.TermMonths!.Value),
            request.FirstDueDate!.Value);

    /// <summary>
    /// An unknown currency code is an <see cref="ArgumentException"/> (400); a bad amount is 422 from the domain. The
    /// contract allows 33 digits and a <see cref="decimal"/> holds 28: trailing zeros of the fraction are dropped, and
    /// an amount that still does not fit has more decimals than any currency, which is refused. Nothing is rounded.
    /// </summary>
    internal static Money ToMoney(Dto.Money dto)
    {
        string text = dto.Amount!;
        (BigInteger unscaled, int scale) = Split(text);
        Currency currency = CurrencyOf(dto.Currency!);
        return new Money(ToDecimal(text, unscaled, scale, currency), currency);
    }

    internal static Dto.Money ToDto(Money money) => new()
    {
        Amount = money.Amount.ToString(CultureInfo.InvariantCulture),
        Currency = money.Currency.CurrencyCode,
    };

    internal static Dto.Loan ToDto(Loan loan) => new()
    {
        Id = loan.Id.Value,
        BorrowerId = loan.Borrower.Value,
        State = StateOf(loan.State),
        Principal = ToDto(loan.Principal),
        Outstanding = ToDto(loan.Outstanding),
        AnnualInterestRatePercent = loan.Rate.AnnualPercent.ToString(CultureInfo.InvariantCulture),
        TermMonths = loan.Term.Months,
        DaysPastDue = loan.State is Delinquent delinquent ? delinquent.DaysPastDue : null,
    };

    internal static Dto.LoanSchedule ToScheduleDto(Loan loan) => new()
    {
        LoanId = loan.Id.Value,
        Installments = loan.Schedule.Installments.Select(ToDto).ToList(),
    };

    internal static Dto.PaymentResult ToDto(PaymentApplication payment) => new()
    {
        PaymentId = payment.PaymentId.Value,
        Applied = ToDto(payment.Applied),
        Excess = ToDto(payment.Excess),
        Lines = payment.Lines.Select(line => new Dto.InstallmentAllocation
        {
            InstallmentNumber = line.InstallmentNumber,
            Interest = ToDto(line.Interest),
            Principal = ToDto(line.Principal),
        }).ToList(),
    };

    private static Dto.Installment ToDto(Installment i) => new()
    {
        Number = i.Number,
        DueDate = i.DueDate,
        PrincipalDue = ToDto(i.PrincipalDue),
        InterestDue = ToDto(i.InterestDue),
        PrincipalPaid = ToDto(i.PrincipalPaid),
        InterestPaid = ToDto(i.InterestPaid),
        Settled = i.IsSettled(),
    };

    private static Dto.LoanState StateOf(LoanState state) => state.Match(
        draft: _ => Dto.LoanState.DRAFT,
        active: _ => Dto.LoanState.ACTIVE,
        delinquent: _ => Dto.LoanState.DELINQUENT,
        paidInFull: _ => Dto.LoanState.PAID_IN_FULL,
        closed: _ => Dto.LoanState.CLOSED);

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

    /// <summary>The digits and the scale of <c>-?[0-9]+(\.[0-9]+)?</c>, like <c>new BigDecimal(text)</c>.</summary>
    private static (BigInteger Unscaled, int Scale) Split(string text)
    {
        int point = text.IndexOf('.');
        string digits = point < 0 ? text : text.Remove(point, 1);
        if (!BigInteger.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out BigInteger unscaled))
        {
            throw new ArgumentException("Character array is missing \"exponent\" mark 'e' or 'E'.");
        }

        return (unscaled, point < 0 ? 0 : text.Length - point - 1);
    }

    private static decimal ToDecimal(string text, BigInteger unscaled, int scale, Currency currency)
    {
        if (DigitCount(unscaled) <= DecimalDigits)
        {
            return decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
        }

        while (scale > 0 && (unscaled % 10).IsZero)
        {
            unscaled /= 10;
            scale--;
        }

        if (DigitCount(unscaled) <= DecimalDigits)
        {
            return decimal.Parse(DecimalText.Format(unscaled, scale), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // The Java text of the same value: BigDecimal.toString() of the amount as sent.
        (BigInteger sent, int sentScale) = Split(text);
        string shown = DecimalText.Format(sent, sentScale);
        if (sent.Sign < 0)
        {
            throw new InvalidAmount("Amount must not be negative: " + shown);
        }

        int digits = Math.Max(currency.DefaultFractionDigits, 0);
        throw new InvalidAmount("Amount " + shown + " has more than " + digits + " decimals for " + currency.CurrencyCode);
    }

    private static int DigitCount(BigInteger value) => BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture).Length;
}
