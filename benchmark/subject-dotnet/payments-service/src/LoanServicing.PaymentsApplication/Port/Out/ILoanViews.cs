using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.Out;

/// <summary>The local <c>loan_view</c> (ADR-0022): a cache of loan currency and state, filled from loan events.</summary>
public interface ILoanViews
{
    LoanView? Find(LoanId loanId);

    /// <summary>
    /// Inserts the loan, or updates its state (and its currency if <paramref name="currency"/> is not null).
    /// Returns false when the loan is not known and no currency was given, so nothing was stored.
    /// </summary>
    bool Upsert(LoanId loanId, Currency? currency, string state);

    sealed record LoanView(LoanId LoanId, Currency Currency, string State);
}
