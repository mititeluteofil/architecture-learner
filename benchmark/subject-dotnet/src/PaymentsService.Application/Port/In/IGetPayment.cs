using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Application.Port.In;

public interface IGetPayment
{
    /// <summary>Throws <c>PaymentNotFound</c> when there is no such payment.</summary>
    PaymentView Handle(Query query);

    sealed record Query(Guid PaymentId);

    /// <summary>A payment and where its saga stands.</summary>
    sealed record PaymentView(Guid PaymentId, Guid LoanId, Money Amount, DateOnly ReceivedOn, SagaState State);
}
