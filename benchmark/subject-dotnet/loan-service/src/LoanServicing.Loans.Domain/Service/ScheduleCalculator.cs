using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Service;

/// <summary>Annuity schedule maths: ToEven to the currency decimals; the last installment absorbs the rounding remainder.</summary>
public static class ScheduleCalculator
{
    private const decimal MonthsPercent = 1200m;

    public static RepaymentSchedule Annuity(Money principal, InterestRate rate, Term term, DateOnly firstDue)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        var monthlyRate = rate.AnnualPercent / MonthsPercent;
        var payment = Payment(principal, monthlyRate, term.Months);

        var installments = new List<Installment>(term.Months);
        var balance = principal;
        for (var n = 1; n <= term.Months; n++)
        {
            var interest = balance.Times(monthlyRate, MidpointRounding.ToEven);
            Money principalDue;
            if (n == term.Months)
            {
                principalDue = balance;
            }
            else
            {
                principalDue = payment.Minus(interest);
                if (!principalDue.IsPositive)
                {
                    principalDue = Money.Zero(principal.Currency);
                }
                else if (principalDue.Amount > balance.Amount)
                {
                    principalDue = balance;
                }
            }

            installments.Add(Installment.Due(n, firstDue.AddMonths(n - 1), principalDue, interest));
            balance = balance.Minus(principalDue);
        }

        return new RepaymentSchedule(installments);
    }

    private static Money Payment(Money principal, decimal monthlyRate, int months)
    {
        decimal raw;
        if (monthlyRate == 0m)
        {
            raw = principal.Amount / months;
        }
        else
        {
            var growth = Pow(1m + monthlyRate, months);
            raw = principal.Amount * monthlyRate * growth / (growth - 1m);
        }

        var digits = Math.Max(principal.Currency.DefaultFractionDigits, 0);
        return new Money(decimal.Round(raw, digits, MidpointRounding.ToEven), principal.Currency);
    }

    private static decimal Pow(decimal value, int exponent)
    {
        var result = 1m;
        var basis = value;
        while (exponent > 0)
        {
            if ((exponent & 1) == 1)
            {
                result *= basis;
            }

            exponent >>= 1;
            if (exponent > 0)
            {
                basis *= basis;
            }
        }

        return result;
    }
}
