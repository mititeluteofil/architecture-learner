using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsApplication.Service;

internal sealed class SweepSagasService : ISweepSagas
{
    internal const int Batch = 50;

    private readonly ISagaRepository _sagas;
    private readonly IPaymentRepository _payments;
    private readonly SagaEngine _engine;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    internal SweepSagasService(ISagaRepository sagas, IPaymentRepository payments, SagaEngine engine,
        IUnitOfWork unitOfWork, TimeProvider clock, ILogger log)
    {
        _sagas = sagas;
        _payments = payments;
        _engine = engine;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _log = log;
    }

    public int Sweep()
    {
        IReadOnlyList<SagaId> due = _unitOfWork.InTransaction(() => _sagas.FindDueAwaitingLoan(_clock.GetUtcNow(), Batch));
        int handled = 0;
        foreach (SagaId id in due)
        {
            try
            {
                if (_unitOfWork.InTransaction(() => TimeOut(id)))
                {
                    handled++;
                }
            }
            catch (Exception e)
            {
                _log.LogWarning(e, "Sweeping saga {SagaId} failed; it is retried on the next run", id);
            }
        }

        return handled;
    }

    /// <summary>Re-checks under the lock: a reply may have arrived since the saga was found.</summary>
    private bool TimeOut(SagaId id)
    {
        Saga? saga = _sagas.LockById(id);
        if (saga is null || saga.State is not SagaState.AwaitingLoan || !saga.IsDue(_clock.GetUtcNow()))
        {
            return false;
        }

        Payment payment = _payments.FindById(saga.PaymentId)
            ?? throw new InvalidOperationException("Saga " + id + " has no payment " + saga.PaymentId);
        _engine.Run(saga, payment, new SagaInput.Timeout());
        return true;
    }
}
