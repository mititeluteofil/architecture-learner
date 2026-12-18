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

    /// <summary>Names every event, so an eighth event breaks the build of its callers.</summary>
    public abstract T Match<T>(
        Func<LoanOriginated, T> loanOriginated,
        Func<LoanActivated, T> loanActivated,
        Func<PaymentApplied, T> paymentApplied,
        Func<LoanDelinquent, T> loanDelinquent,
        Func<LoanCured, T> loanCured,
        Func<LoanPaidInFull, T> loanPaidInFull,
        Func<LoanClosed, T> loanClosed);
}
