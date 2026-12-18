namespace LoanServicing.LoanService.Domain.Error;

/// <summary>No loan exists for the given id.</summary>
public sealed class LoanNotFound : DomainException
{
    public const string ErrorCode = "loan-not-found";

    public Guid LoanId { get; }

    public LoanNotFound(Guid loanId) : base($"Loan not found: {loanId}")
    {
        LoanId = loanId;
    }

    public override string Code => ErrorCode;
}
