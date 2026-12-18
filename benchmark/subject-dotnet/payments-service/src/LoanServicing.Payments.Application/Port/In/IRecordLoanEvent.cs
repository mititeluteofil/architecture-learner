using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.In;

/// <summary>Keeps the local loan_view up to date from loan.events.v1; it never leads to a command.</summary>
public interface IRecordLoanEvent
{
    void Record(Notice notice);

    /// <summary>Currency is null for events that do not carry it.</summary>
    sealed record Notice(LoanId LoanId, string? Currency, string State, DateTimeOffset At);
}
