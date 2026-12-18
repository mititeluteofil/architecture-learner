using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanBootstrap.Memory;

/// <summary>No rates are available, so a payment in another currency is refused with 422 (ADR-0001).</summary>
public sealed class NoExchangeRates : IExchangeRates
{
    public decimal? Rate(Currency from, Currency to) => null;
}
