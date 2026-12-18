using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Application.Service;

/// <summary>
/// The refund step: its own step with its own event, so it can fail and be retried (spec). A refund the gateway
/// cannot issue stays <c>REQUESTED</c> with its attempts counted, and the next run tries it again. The gateway call
/// happens inside the transaction, so a rolled-back run issues the refund again: the gateway is idempotent per refund id.
/// </summary>
public sealed class IssueRequestedRefundsService : IIssueRequestedRefunds
{
    public const int Batch = 20;

    private readonly IRefundRequests _requests;
    private readonly IRefundGateway _gateway;
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;
    private readonly IPaymentMessages _messages;
    private readonly SagaActions _actions;
    private readonly TimeProvider _clock;
    private readonly SagaPolicy _policy;
    private readonly ILogger<IssueRequestedRefundsService> _log;

    public IssueRequestedRefundsService(
        IRefundRequests requests,
        IRefundGateway gateway,
        IPaymentRepository payments,
        ISagaRepository sagas,
        IPaymentMessages messages,
        ISagaAlerts alerts,
        TimeProvider clock,
        SagaPolicy policy,
        ILogger<IssueRequestedRefundsService> log)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(sagas);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(log);
        _requests = requests;
        _gateway = gateway;
        _payments = payments;
        _sagas = sagas;
        _messages = messages;
        _actions = new SagaActions(messages, requests, alerts);
        _clock = clock;
        _policy = policy;
        _log = log;
    }

    public int Issue()
    {
        var issued = 0;
        foreach (var refund in _requests.LockRequested(Batch))
        {
            try
            {
                _gateway.Issue(refund.Id, refund.PaymentId, refund.Amount);
            }
            catch (Exception e)
            {
                _requests.RecordFailure(refund.Id);
                _log.LogWarning(
                    "Refund {RefundId} could not be issued (attempt {Attempt}): {Error}",
                    refund.Id, refund.Attempts + 1, e.ToString());
                continue;
            }

            var payment = _payments.FindById(refund.PaymentId)
                ?? throw new InvalidOperationException($"Refund {refund.Id} has no payment");
            _requests.MarkIssued(refund.Id);
            _messages.RefundIssued(refund.Id, payment, refund.Amount);
            var saga = _sagas.FindById(refund.SagaId)
                ?? throw new InvalidOperationException($"Refund {refund.Id} has no saga");
            var transition = saga.Handle(new SagaInput.RefundIssued(refund.Id), _clock.GetUtcNow(), _policy);
            if (transition.Changed)
            {
                _sagas.Save(saga);
                _actions.Execute(transition, saga, payment);
            }

            issued++;
        }

        return issued;
    }
}
