using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Tests.Fixture;

public sealed class StubExchangeRates(decimal rate) : IExchangeRates
{
    public int Calls { get; private set; }

    public decimal Rate(Currency from, Currency to)
    {
        Calls++;
        return rate;
    }
}
