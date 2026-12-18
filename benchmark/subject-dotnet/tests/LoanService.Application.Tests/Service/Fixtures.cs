using System.Globalization;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Tests.Service;

internal static class Fixtures
{
    public static readonly Currency Eur = Currency.Of("EUR");
    public static readonly Currency Usd = Currency.Of("USD");
    public static readonly DateOnly Today = new(2025, 1, 10);
    public static readonly DateOnly FirstDue = new(2025, 2, 10);

    public static Money EurAmount(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Eur);

    public static PaymentId NewPaymentId() => new(Guid.NewGuid());

    /// <summary>100.00 EUR at 0% over 4 months (installments of 25.00), first due <see cref="FirstDue"/>.</summary>
    public static IOriginateLoan.Command OriginateCommand() =>
        new(new BorrowerId(Guid.NewGuid()), EurAmount("100.00"), new InterestRate(0m), new Term(4), FirstDue);

    /// <summary>Stores a loan directly (draft or activated) with its creation events already pulled.</summary>
    public static Loan Stored(InMemoryLoanRepository repository, bool activated)
    {
        var c = OriginateCommand();
        var loan = Loan.Originate(LoanId.NewId(), c.Borrower, c.Principal, c.Rate, c.Term, c.FirstDue);
        if (activated)
        {
            loan.Activate(Today);
        }

        loan.PullEvents();
        repository.Save(loan);
        return loan;
    }
}

/// <summary>Stub rate source that counts its lookups; a null rate means "no rate available".</summary>
internal sealed class StubExchangeRates(decimal? rate) : IExchangeRates
{
    public int Lookups { get; private set; }

    public decimal? Rate(Currency from, Currency to)
    {
        Lookups++;
        return rate;
    }
}
