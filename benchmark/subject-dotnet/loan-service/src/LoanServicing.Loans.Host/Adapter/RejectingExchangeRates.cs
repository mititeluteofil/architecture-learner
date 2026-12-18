using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Host.Adapter;

/// <summary>No rates source exists yet, so every conversion is refused (HTTP 422 via InvalidAmount).</summary>
public sealed class RejectingExchangeRates : IExchangeRates
{
    public decimal Rate(Currency from, Currency to) =>
        throw new InvalidAmount($"No exchange rate available from {from.Code} to {to.Code}");
}
