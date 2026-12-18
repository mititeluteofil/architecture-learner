using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Application.Port.Out;

public interface ISagaRepository
{
    /// <summary>
    /// Inserts a saga of version 0, or updates a stored one if its version is still the one the saga was loaded with.
    /// Otherwise it throws <c>ConcurrentModification</c>, and nothing is written.
    /// </summary>
    void Save(PaymentAllocationSaga saga);

    PaymentAllocationSaga? FindById(Guid id);

    PaymentAllocationSaga? FindByPaymentId(Guid paymentId);

    /// <summary>
    /// Locks up to <paramref name="limit"/> sagas that wait for the loan and whose deadline is not after
    /// <paramref name="now"/>, skipping those another sweeper holds. The lock lasts until the surrounding transaction ends.
    /// </summary>
    IReadOnlyList<PaymentAllocationSaga> LockTimedOut(DateTimeOffset now, int limit);
}
