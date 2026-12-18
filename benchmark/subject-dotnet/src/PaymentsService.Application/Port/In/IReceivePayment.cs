using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.In;

/// <summary>Stores a payment and starts its allocation saga (ADR-0023); the loan is told over Kafka, not called.</summary>
public interface IReceivePayment
{
    IGetPayment.PaymentView Handle(Command command);

    sealed record Command(Guid LoanId, Money Amount, DateOnly ReceivedOn);
}
