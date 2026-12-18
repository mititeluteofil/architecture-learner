using LoanServicing.PaymentsService.Application.Error;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Application.Testing;

/// <summary>Keeps sagas as stored snapshots, with the same version check as the database.</summary>
public sealed class InMemorySagaRepository : ISagaRepository
{
    private readonly Dictionary<Guid, PaymentAllocationSaga> _stored = [];
    private readonly Lock _lock = new();

    public void Save(PaymentAllocationSaga saga)
    {
        lock (_lock)
        {
            var storedVersion = _stored.TryGetValue(saga.Id, out var current) ? current.Version : 0;
            if (storedVersion != saga.Version)
            {
                throw new ConcurrentModification(saga.Id);
            }

            _stored[saga.Id] = PaymentAllocationSaga.Reconstitute(
                saga.Id, saga.PaymentId, saga.LoanId, saga.Amount, saga.State, saga.Version + 1);
        }
    }

    public PaymentAllocationSaga? FindById(Guid id)
    {
        lock (_lock)
        {
            return _stored.TryGetValue(id, out var saga) ? Copy(saga) : null;
        }
    }

    public PaymentAllocationSaga? FindByPaymentId(Guid paymentId)
    {
        lock (_lock)
        {
            var saga = _stored.Values.FirstOrDefault(s => s.PaymentId == paymentId);
            return saga is null ? null : Copy(saga);
        }
    }

    public IReadOnlyList<PaymentAllocationSaga> LockTimedOut(DateTimeOffset now, int limit)
    {
        lock (_lock)
        {
            return _stored.Values
                .Where(s => s.State is SagaState.AwaitingLoan waiting && waiting.Deadline <= now)
                .Take(limit)
                .Select(Copy)
                .ToList();
        }
    }

    public IReadOnlyList<PaymentAllocationSaga> All()
    {
        lock (_lock)
        {
            return _stored.Values.Select(Copy).ToList();
        }
    }

    private static PaymentAllocationSaga Copy(PaymentAllocationSaga saga) =>
        PaymentAllocationSaga.Reconstitute(
            saga.Id, saga.PaymentId, saga.LoanId, saga.Amount, saga.State, saga.Version);
}
