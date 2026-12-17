using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

internal static class TestLoans
{
    public static readonly Currency Eur = Currency.Of("EUR");
    public static readonly Guid Borrower = Guid.Parse("0190a1b2-0000-7000-8000-000000000001");

    public static Loan Draft() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Borrower), new Money(1200.00m, Eur),
            new InterestRate(6m), new Term(12), new DateOnly(2026, 2, 1));

    public static Loan Active()
    {
        var loan = Draft();
        loan.Activate(new DateOnly(2026, 1, 15));
        return loan;
    }

    public static string OriginateBody() =>
        $$"""
        {"borrowerId":"{{Borrower}}","principal":{"amount":"1200.00","currency":"EUR"},
         "annualRatePercent":6,"termMonths":12,"firstDueDate":"2026-02-01"}
        """;
}
