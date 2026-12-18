using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.In;

/// <summary>Receives money for a loan and starts its allocation saga. Replaying an idempotency key returns the same payment.</summary>
public interface IReceivePayment
{
    PaymentView Receive(Command command);

    sealed record Command(LoanId LoanId, Money Amount, DateOnly ReceivedOn, string IdempotencyKey);
}
