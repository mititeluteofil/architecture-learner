using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.In;

/// <summary>
/// Caches what loan-service tells on <c>loan.events.v1</c> in <c>loan_view</c> (ADR-0022): payments never reads
/// loan tables. <c>Currency</c> is null for events that do not carry it.
/// </summary>
public interface ITrackLoan
{
    void Handle(Guid messageId, LoanChange change);

    sealed record LoanChange(Guid LoanId, string State, Currency? Currency);
}
