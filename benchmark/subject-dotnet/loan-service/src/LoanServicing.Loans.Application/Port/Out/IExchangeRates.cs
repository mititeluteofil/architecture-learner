using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.Out;

public interface IExchangeRates
{
    /// <summary>Units of <paramref name="to"/> per one unit of <paramref name="from"/>.</summary>
    decimal Rate(Currency from, Currency to);
}
