using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.Out;

public interface ILoanViewRepository
{
    /// <summary>Inserts or updates; a null currency keeps the stored one. An older event never overwrites a newer one.</summary>
    void Upsert(LoanId loanId, string? currency, string state, DateTimeOffset at);

    LoanView? Find(LoanId loanId);
}
