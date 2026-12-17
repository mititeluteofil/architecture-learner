using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Service;

/// <summary>Pure annuity maths: monthly, HALF_EVEN at the currency's minor unit, last installment absorbs the remainder.</summary>
public static class ScheduleCalculator
{
    private const RoundingMode Rounding = RoundingMode.HalfEven;

    public static RepaymentSchedule Annuity(Money principal, InterestRate rate, Term term, DateOnly firstDue)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);
        if (!principal.IsPositive())
        {
            throw new InvalidAmount("Principal must be positive");
        }

        Currency currency = principal.Currency;
        int digits = Math.Max(currency.DefaultFractionDigits, 0);
        int n = term.Months;
        BigDecimal monthly = rate.Monthly(BigDecimal.Decimal128);
        BigDecimal amount = BigDecimal.FromDecimal(principal.Amount);

        BigDecimal level;
        if (monthly.Signum == 0)
        {
            level = amount.Divide(BigDecimal.FromInt(n), BigDecimal.Decimal128);
        }
        else
        {
            BigDecimal growth = BigDecimal.One.Add(monthly).Pow(n, BigDecimal.Decimal128);
            level = amount.Multiply(monthly).Multiply(growth)
                .Divide(growth.Subtract(BigDecimal.One), BigDecimal.Decimal128);
        }

        level = level.SetScale(digits, Rounding);

        var installments = new List<Installment>(n);
        Money balance = principal;
        for (int k = 1; k <= n; k++)
        {
            Money interest = balance.Times(monthly, Rounding);
            Money principalPart;
            if (k == n)
            {
                principalPart = balance;
            }
            else
            {
                BigDecimal part = level.Subtract(BigDecimal.FromDecimal(interest.Amount)).Max(BigDecimal.Zero);
                principalPart = new Money(part.ToDecimal(), currency);
                if (principalPart.CompareTo(balance) > 0)
                {
                    principalPart = balance;
                }
            }

            // AddMonths on the first due date (not the previous one) keeps month-end days: 31 Jan, 28 Feb, 31 Mar.
            installments.Add(Installment.Scheduled(k, firstDue.AddMonths(k - 1), principalPart, interest));
            balance = balance.Minus(principalPart);
        }

        return new RepaymentSchedule(installments);
    }
}
