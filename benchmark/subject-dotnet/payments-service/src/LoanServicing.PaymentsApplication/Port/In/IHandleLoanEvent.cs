using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.In;

/// <summary>
/// Caches what <c>loan.events.v1</c> says about a loan: its currency and state (ADR-0022). Only a cache: a payment
/// is never decided from it. <c>Currency</c> is null except on <c>LoanOriginated</c>.
/// </summary>
public interface IHandleLoanEvent
{
    void Handle(Command command);

    sealed record Command(Guid MessageId, LoanId LoanId, string State, Currency? Currency);
}
