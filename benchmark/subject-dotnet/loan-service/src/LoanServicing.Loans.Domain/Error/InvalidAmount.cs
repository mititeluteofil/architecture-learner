namespace LoanServicing.Loans.Domain.Error;

public sealed class InvalidAmount(string message) : DomainException("invalid-amount", message);
