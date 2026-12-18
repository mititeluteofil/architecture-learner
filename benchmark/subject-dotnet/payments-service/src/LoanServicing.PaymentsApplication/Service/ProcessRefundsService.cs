using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsApplication.Service;

/// <summary>
/// The refund step of the saga. The gateway is called under the saga's row lock, so two replicas never refund one
/// payment twice; the refund id is the gateway's idempotency key anyway. A refund that throws is a failed refund.
/// </summary>
internal sealed class ProcessRefundsService : IProcessRefunds
{
    private readonly ISagaRepository _sagas;
    private readonly IPaymentRepository _payments;
    private readonly IRefundRepository _refunds;
    private readonly IRefundGateway _gateway;
    private readonly SagaEngine _engine;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    internal ProcessRefundsService(ISagaRepository sagas, IPaymentRepository payments, IRefundRepository refunds,
        IRefundGateway gateway, SagaEngine engine, IUnitOfWork unitOfWork, TimeProvider clock, ILogger log)
    {
        _sagas = sagas;
        _payments = payments;
        _refunds = refunds;
        _gateway = gateway;
        _engine = engine;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _log = log;
    }

    public int Process()
    {
        IReadOnlyList<SagaId> due = _unitOfWork.InTransaction(() => _sagas.FindDueRefunds(_clock.GetUtcNow(), SweepSagasService.Batch));
        int attempted = 0;
        foreach (SagaId id in due)
        {
            try
            {
                if (_unitOfWork.InTransaction(() => Refund(id)))
                {
                    attempted++;
                }
            }
            catch (Exception e)
            {
                _log.LogWarning(e, "Refund for saga {SagaId} could not be recorded; it is retried on the next run", id);
            }
        }

        return attempted;
    }

    private bool Refund(SagaId id)
    {
        Saga? saga = _sagas.LockById(id);
        if (saga is null || saga.State is not SagaState.RefundPending pending || !saga.IsDue(_clock.GetUtcNow()))
        {
            return false;
        }

        Payment payment = _payments.FindById(saga.PaymentId)
            ?? throw new InvalidOperationException("Saga " + id + " has no payment " + saga.PaymentId);
        Refund refund = _refunds.FindByPayment(saga.PaymentId)
            ?? throw new InvalidOperationException("Saga " + id + " is owed a refund that does not exist");
        bool succeeded;
        try
        {
            _gateway.Refund(refund);
            succeeded = true;
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "Refund {RefundId} of payment {PaymentId} failed (attempt {Attempt})",
                refund.Id, refund.PaymentId, refund.Attempts + 1);
            succeeded = false;
        }

        bool finalAttempt = pending.Failures >= PaymentAllocationSaga.MaxRefundRetries;
        _refunds.Save(succeeded ? refund.Succeeded() : refund.Failed(finalAttempt));
        _engine.Run(saga, payment, succeeded ? new SagaInput.RefundSucceeded() : new SagaInput.RefundFailed());
        return true;
    }
}
