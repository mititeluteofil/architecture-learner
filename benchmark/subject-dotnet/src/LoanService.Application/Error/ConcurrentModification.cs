namespace LoanServicing.LoanService.Application.Error;

/// <summary>
/// The loan was changed by someone else between loading and saving (ADR-0019). Not a <c>DomainException</c>:
/// it says nothing about the business rules, and callers retry it (ADR-0024) rather than reject the request.
/// </summary>
public sealed class ConcurrentModification : Exception
{
    public const string ErrorCode = "concurrent-modification";

    public Guid LoanId { get; }

    public ConcurrentModification(Guid loanId)
        : base($"Loan {loanId} was modified concurrently; retry the request")
    {
        LoanId = loanId;
    }

    public string Code => ErrorCode;
}
