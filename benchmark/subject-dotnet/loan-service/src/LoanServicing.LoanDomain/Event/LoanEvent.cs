using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

/// <summary>
/// Facts recorded by the <see cref="Loan"/> aggregate (ADR-0011). The set is closed: only this assembly can derive.
/// </summary>
public abstract record LoanEvent
{
    private protected LoanEvent(LoanId loanId)
    {
        ArgumentNullException.ThrowIfNull(loanId);
        LoanId = loanId;
    }

    public LoanId LoanId { get; }
}
