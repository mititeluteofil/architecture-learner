using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsApplication.Service;

/// <summary>
/// Inbox, then saga, in one transaction (ADR-0024). The saga row is locked first, so a reply and the sweeper never
/// work on one saga at once. A reply for a command the saga did not send is dropped; a duplicate or late reply is
/// dropped by the saga itself, which logs it.
/// </summary>
internal sealed class HandleLoanReplyService : IHandleLoanReply
{
    private readonly IInbox _inbox;
    private readonly ISagaRepository _sagas;
    private readonly IPaymentRepository _payments;
    private readonly SagaEngine _engine;
    private readonly ILogger _log;

    internal HandleLoanReplyService(IInbox inbox, ISagaRepository sagas, IPaymentRepository payments, SagaEngine engine, ILogger log)
    {
        _inbox = inbox;
        _sagas = sagas;
        _payments = payments;
        _engine = engine;
        _log = log;
    }

    public void Handle(IHandleLoanReply.Reply reply)
    {
        if (!_inbox.FirstTime(reply.MessageId))
        {
            return;
        }

        var sagaId = new SagaId(reply.SagaId);
        Saga? saga = _sagas.LockById(sagaId);
        if (saga is null)
        {
            _log.LogWarning("Reply {MessageId} is for unknown saga {SagaId}; dropped", reply.MessageId, sagaId);
            return;
        }

        if (PaymentAllocationSaga.CommandId(sagaId, Step.APPLY_TO_LOAN) != reply.CommandId)
        {
            _log.LogWarning("Reply {MessageId} answers command {CommandId}, which saga {SagaId} never sent; dropped",
                reply.MessageId, reply.CommandId, sagaId);
            return;
        }

        Payment payment = _payments.FindById(saga.PaymentId)
            ?? throw new InvalidOperationException("Saga " + sagaId + " has no payment " + saga.PaymentId);
        SagaInput input = reply switch
        {
            IHandleLoanReply.Applied applied => new SagaInput.LoanApplied(applied.AppliedAmount, applied.Excess),
            IHandleLoanReply.Rejected rejected => new SagaInput.LoanRejected(rejected.Reason),
            _ => throw new ArgumentOutOfRangeException(nameof(reply)),
        };
        _engine.Run(saga, payment, input);
    }
}
