using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Application.Service;

/// <summary>
/// Steps 3a to 3c: feeds a reply to its saga. The inbox row, the new saga state and what follows from it (an event,
/// a refund request) are one transaction, so a redelivered reply changes nothing (ADR-0024). A reply the saga no
/// longer waits for is ignored by the saga itself.
/// </summary>
public sealed class HandleLoanReplyService : IHandleLoanReply
{
    private readonly IInbox _inbox;
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;
    private readonly SagaActions _actions;
    private readonly TimeProvider _clock;
    private readonly SagaPolicy _policy;
    private readonly ILogger<HandleLoanReplyService> _log;

    public HandleLoanReplyService(
        IInbox inbox,
        IPaymentRepository payments,
        ISagaRepository sagas,
        IPaymentMessages messages,
        IRefundRequests refunds,
        ISagaAlerts alerts,
        TimeProvider clock,
        SagaPolicy policy,
        ILogger<HandleLoanReplyService> log)
    {
        ArgumentNullException.ThrowIfNull(inbox);
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(sagas);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(log);
        _inbox = inbox;
        _payments = payments;
        _sagas = sagas;
        _actions = new SagaActions(messages, refunds, alerts);
        _clock = clock;
        _policy = policy;
        _log = log;
    }

    public void Handle(Guid messageId, IHandleLoanReply.Reply reply)
    {
        if (!_inbox.FirstDelivery(messageId))
        {
            _log.LogInformation("Reply {MessageId} was already handled; skipping", messageId);
            return;
        }

        var saga = _sagas.FindById(reply.SagaId);
        if (saga is null)
        {
            _log.LogWarning("Reply {MessageId} is for unknown saga {SagaId}; ignoring it", messageId, reply.SagaId);
            return;
        }

        SagaInput input = reply switch
        {
            IHandleLoanReply.Reply.Applied applied => new SagaInput.LoanApplied(
                applied.CommandId, applied.AppliedAmount, applied.Excess),
            IHandleLoanReply.Reply.Rejected rejected => new SagaInput.LoanRejected(rejected.CommandId, rejected.Reason),
            _ => throw new InvalidOperationException($"Unknown reply {reply}"),
        };
        var transition = saga.Handle(input, _clock.GetUtcNow(), _policy);
        if (!transition.Changed)
        {
            _log.LogInformation(
                "Reply {MessageId} changes nothing in saga {SagaId} (state {State})",
                messageId, saga.Id, saga.State.StateName);
            return;
        }

        var payment = _payments.FindById(saga.PaymentId)
            ?? throw new InvalidOperationException($"Saga {saga.Id} has no payment");
        _sagas.Save(saga);
        _actions.Execute(transition, saga, payment);
    }
}
