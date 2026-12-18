using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Port.Out;

public interface ISagaRepository
{
    void Insert(PaymentAllocationSaga saga);

    /// <summary>Stores the saga if it still has the version it was read with; throws SagaConcurrentModification if not.</summary>
    void Update(PaymentAllocationSaga saga);

    PaymentAllocationSaga? FindById(SagaId id);

    PaymentAllocationSaga? FindByPaymentId(PaymentId paymentId);

    /// <summary>Sagas waiting for loan-service whose deadline is at or before now, oldest deadline first.</summary>
    IReadOnlyList<SagaId> FindDue(DateTimeOffset now, int limit);
}
