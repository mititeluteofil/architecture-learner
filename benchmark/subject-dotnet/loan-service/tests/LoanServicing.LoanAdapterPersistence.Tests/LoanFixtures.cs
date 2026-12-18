using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanAdapterPersistence.Tests;

/// <summary>Loans in each of the five states, built only through the domain's own commands.</summary>
internal static class LoanFixtures
{
    internal static readonly Currency Eur = Currency.GetInstance("EUR");
    internal static readonly DateOnly ActiveSince = new(2024, 1, 1);

    internal static Money EurAmount(string amount) => new(decimal.Parse(amount, global::System.Globalization.CultureInfo.InvariantCulture), Eur);

    internal static Loan Draft() => Loan.Originate(
        LoanId.NewId(), new BorrowerId(Guid.NewGuid()), EurAmount("1000.00"), InterestRate.OfPercent("7.25"), new Term(3), new DateOnly(2024, 2, 1));

    internal static Loan Active()
    {
        Loan loan = Draft();
        loan.Activate(ActiveSince);
        return loan;
    }

    /// <summary>33 days past due on the first installment.</summary>
    internal static Loan Delinquent()
    {
        Loan loan = Active();
        loan.EvaluateDelinquency(new DateOnly(2024, 3, 5), DelinquencyPolicy.Standard());
        return loan;
    }

    internal static Loan PaidInFull()
    {
        Loan loan = Active();
        loan.ApplyPayment(PaymentId.NewId(), loan.Schedule.TotalOutstanding(), new DateOnly(2024, 1, 15));
        return loan;
    }

    internal static Loan Closed()
    {
        Loan loan = PaidInFull();
        loan.Close(new DateOnly(2024, 1, 20));
        return loan;
    }

    /// <summary>Delinquent, then the first installment is paid and the next evaluation cures it.</summary>
    internal static Loan Cured()
    {
        Loan loan = Delinquent();
        Installment first = loan.Schedule.Installments[0];
        loan.ApplyPayment(PaymentId.NewId(), first.PrincipalDue.Plus(first.InterestDue), new DateOnly(2024, 3, 5));
        loan.EvaluateDelinquency(new DateOnly(2024, 3, 5), DelinquencyPolicy.Standard());
        return loan;
    }
}
