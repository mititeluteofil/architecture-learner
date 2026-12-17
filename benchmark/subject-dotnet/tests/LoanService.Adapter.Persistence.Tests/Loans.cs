using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>Loans in each lifecycle state, built only through the domain's own commands.</summary>
internal static class Loans
{
    internal static readonly Currency Eur = Currency.Of("EUR");
    internal static readonly DateOnly FirstDue = new(2025, 2, 1);
    internal static readonly DateOnly Activated = new(2025, 1, 10);

    internal static Money EurAmount(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    internal static PaymentId PaymentId() => new(Guid.NewGuid());

    internal static Loan Draft() => Draft("6");

    internal static Loan Draft(string ratePercent) =>
        Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), EurAmount("1200.00"),
            new InterestRate(decimal.Parse(ratePercent, System.Globalization.CultureInfo.InvariantCulture)), new Term(12), FirstDue);

    internal static Loan Active()
    {
        var loan = Draft();
        loan.Activate(Activated);
        return loan;
    }

    internal static Loan PartiallyPaid()
    {
        var loan = Active();
        loan.ApplyPayment(PaymentId(), EurAmount("100.50"), new DateOnly(2025, 2, 1));
        return loan;
    }

    internal static Loan Delinquent()
    {
        var loan = Active();
        loan.EvaluateDelinquency(new DateOnly(2025, 4, 1), DelinquencyPolicy.Standard());
        return loan;
    }

    internal static Loan PaidInFull()
    {
        var loan = Active();
        loan.ApplyPayment(PaymentId(), EurAmount("5000.00"), new DateOnly(2025, 2, 1));
        return loan;
    }

    internal static Loan Closed()
    {
        var loan = PaidInFull();
        loan.Close(new DateOnly(2025, 2, 2));
        return loan;
    }
}
