using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Service;

/// <summary>
/// The refund step. The gateway is asked outside any transaction, with the refund's fixed id, so a crash or a retry
/// between the gateway and the commit asks again and the gateway refunds once. Bookkeeping then commits together:
/// the refund is marked issued, RefundIssued is published and the saga moves on.
/// </summary>
public sealed class IssueRefundsService : IIssueRefunds
{
    internal const int Batch = 50;

    private readonly IRefundRepository _refunds;
    private readonly ISagaRepository _sagas;
    private readonly ISagaMessages _messages;
    private readonly IRefundGateway _gateway;
    private readonly SagaCoordinator _coordinator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    public IssueRefundsService(
        IRefundRepository refunds, ISagaRepository sagas, IPaymentRepository payments, ISagaMessages messages,
        IRefundGateway gateway, ISagaAlerts alerts, IUnitOfWork unitOfWork, TimeProvider clock, SagaPolicy policy)
    {
        _refunds = refunds;
        _sagas = sagas;
        _messages = messages;
        _gateway = gateway;
        _coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public int IssuePending()
    {
        var issued = 0;
        foreach (var refund in _refunds.FindPending(Batch))
        {
            try
            {
                _gateway.Issue(refund.Id, refund.PaymentId, refund.Amount);
            }
            catch (Exception e)
            {
                _unitOfWork.InTransaction(() => _refunds.RecordFailure(refund.Id, e.Message));
                continue;
            }

            try
            {
                if (_unitOfWork.InTransaction(() => Complete(refund)))
                {
                    issued++;
                }
            }
            catch (SagaConcurrentModification)
            {
                // The saga moved under us; the refund is still pending and the next run completes it.
            }
        }

        return issued;
    }

    private bool Complete(Refund refund)
    {
        if (!_refunds.MarkIssued(refund.Id, _clock.GetUtcNow()))
        {
            return false;
        }

        var saga = _sagas.FindById(refund.SagaId)
            ?? throw new InvalidOperationException($"No saga {refund.SagaId} for refund {refund.Id}");
        _messages.Publish(new RefundIssued(
            refund.PaymentId, saga.LoanId, refund.Id, refund.Amount, refund.Cause, _clock.Today()));
        _coordinator.Apply(saga, new SagaInput.RefundDone());
        return true;
    }
}
