using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.In;

/// <summary>Accepts a payment and starts its allocation saga; the loan is told asynchronously (ADR-0023).</summary>
public interface IReceivePayment
{
    IGetPayment.View Execute(Command command);

    /// <summary><c>ReceivedOn</c> is null for "today".</summary>
    sealed record Command(LoanId LoanId, Money Amount, DateOnly? ReceivedOn);
}
