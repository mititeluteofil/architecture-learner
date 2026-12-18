using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.Out;

/// <summary>Rate to convert one unit of <c>from</c> into <c>to</c> (ADR-0001). Null when none is available.</summary>
public interface IExchangeRates
{
    decimal? Rate(Currency from, Currency to);
}
