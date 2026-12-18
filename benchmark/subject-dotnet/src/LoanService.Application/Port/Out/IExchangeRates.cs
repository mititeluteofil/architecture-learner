using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Port.Out;

/// <summary>Conversion rate for ADR-0001's fetch-convert-retry; null when no rate is available.</summary>
public interface IExchangeRates
{
    /// <summary>Units of <paramref name="to"/> for one unit of <paramref name="from"/>.</summary>
    decimal? Rate(Currency from, Currency to);
}
