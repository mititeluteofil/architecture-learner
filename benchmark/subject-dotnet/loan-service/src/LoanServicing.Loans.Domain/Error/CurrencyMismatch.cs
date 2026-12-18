namespace LoanServicing.Loans.Domain.Error;

public sealed class CurrencyMismatch(string left, string right)
    : DomainException("currency-mismatch", $"Currency mismatch: {left} vs {right}");
