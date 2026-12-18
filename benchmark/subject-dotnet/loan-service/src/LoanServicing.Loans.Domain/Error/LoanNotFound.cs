namespace LoanServicing.Loans.Domain.Error;

public sealed class LoanNotFound(string loanId) : DomainException("loan-not-found", $"Loan not found: {loanId}");
