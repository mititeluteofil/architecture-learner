using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Service;

/// <summary>Each overdue saga is handled in its own transaction, so one conflict does not hold up the others.</summary>
public sealed class SweepSagasService : ISweepSagas
{
    internal const int Batch = 50;

    private readonly ISagaRepository _sagas;
    private readonly SagaCoordinator _coordinator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    public SweepSagasService(
        ISagaRepository sagas, IPaymentRepository payments, IRefundRepository refunds, ISagaMessages messages,
        ISagaAlerts alerts, IUnitOfWork unitOfWork, TimeProvider clock, SagaPolicy policy)
    {
        _sagas = sagas;
        _coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public int Sweep()
    {
        var acted = 0;
        foreach (var id in _sagas.FindDue(_clock.GetUtcNow(), Batch))
        {
            try
            {
                var changed = _unitOfWork.InTransaction(() =>
                {
                    var saga = _sagas.FindById(id);
                    return saga is not null
                        && !ReferenceEquals(
                            _coordinator.Apply(saga, new SagaInput.TimerFired(_clock.GetUtcNow())), saga);
                });
                if (changed)
                {
                    acted++;
                }
            }
            catch (SagaConcurrentModification)
            {
                // A reply got there first; the next sweep looks again.
            }
        }

        return acted;
    }
}
