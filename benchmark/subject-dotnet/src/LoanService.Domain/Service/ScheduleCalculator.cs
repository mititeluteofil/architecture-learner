using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Service;

/// <summary>
/// Monthly annuity schedule (ADR-0009). Payment = principal * q^n / (1 + q + ... + q^(n-1)) with
/// q = 1 + monthly rate, which also holds at 0% without dividing by zero. Amounts round HALF_EVEN;
/// the last installment takes the principal remainder. Due dates count from <c>firstDue</c>.
/// The arithmetic uses <see cref="ExactDecimal"/> at 34 digits to match Java's DECIMAL128.
/// </summary>
public static class ScheduleCalculator
{
    private const int Precision = 34;

    private static readonly ExactDecimal MonthsTimesPercent = ExactDecimal.FromDecimal(1200m);

    public static IReadOnlyList<Installment> Annuity(Money principal, InterestRate rate, Term term, DateOnly firstDue)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(rate);
        ArgumentNullException.ThrowIfNull(term);

        var n = term.Months;
        var digits = principal.Currency.DefaultFractionDigits;
        var monthly = ExactDecimal.FromDecimal(rate.AnnualPercent).Divide(MonthsTimesPercent, Precision);
        var q = ExactDecimal.FromDecimal(1m).Add(monthly);
        var sum = ExactDecimal.FromDecimal(0m);
        var power = ExactDecimal.FromDecimal(1m);
        for (var k = 0; k < n; k++)
        {
            sum = sum.Add(power);
            power = power.Multiply(q, Precision);
        }

        var ratio = power.Divide(sum, Precision);
        var payment = new Money(ExactDecimal.FromDecimal(principal.Amount).Multiply(ratio).ToDecimal(digits), principal.Currency);
        var installments = new List<Installment>(n);
        var balance = principal;
        for (var number = 1; number <= n; number++)
        {
            var interest = new Money(
                ExactDecimal.FromDecimal(balance.Amount).Multiply(monthly).ToDecimal(digits), principal.Currency);
            Money principalPart;
            if (number == n)
            {
                principalPart = balance;
            }
            else
            {
                principalPart = payment.Minus(interest);
                if (principalPart.IsNegative)
                {
                    principalPart = Money.Zero(principal.Currency);
                }
                else if (principalPart.CompareTo(balance) > 0)
                {
                    principalPart = balance;
                }
            }

            installments.Add(Installment.Due(number, firstDue.AddMonths(number - 1), principalPart, interest));
            balance = balance.Minus(principalPart);
        }

        return installments;
    }
}
