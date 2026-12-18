using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>payments-service's own copy of what it knows about loans (ADR-0022).</summary>
public interface ILoanViews
{
    sealed record LoanView(Guid LoanId, Currency? Currency, string State);

    /// <summary>Inserts or updates the loan's state; a null <paramref name="currency"/> keeps the known one.</summary>
    void Upsert(Guid loanId, string state, Currency? currency);

    LoanView? Find(Guid loanId);
}
