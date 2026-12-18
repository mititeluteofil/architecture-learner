using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Application.Service;

/// <summary>Turns the actions a saga asks for into port calls. An unknown action throws: a new action must be handled.</summary>
internal sealed class SagaActions
{
    private readonly IPaymentMessages _messages;
    private readonly IRefundRequests _refunds;
    private readonly ISagaAlerts _alerts;

    internal SagaActions(IPaymentMessages messages, IRefundRequests refunds, ISagaAlerts alerts)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(refunds);
        ArgumentNullException.ThrowIfNull(alerts);
        _messages = messages;
        _refunds = refunds;
        _alerts = alerts;
    }

    internal void Execute(Transition transition, PaymentAllocationSaga saga, Payment payment)
    {
        foreach (var action in transition.Actions)
        {
            switch (action)
            {
                case SagaAction.SendApplyPaymentCommand send:
                    _messages.ApplyPaymentToLoan(saga.Id, send.CommandId, payment);
                    break;
                case SagaAction.RequestRefund request:
                    _refunds.Request(request.RefundId, payment.Id.Value, saga.Id, request.Amount);
                    break;
                case SagaAction.PublishPaymentCompleted done:
                    _messages.PaymentCompleted(payment, done.Applied, done.Refunded);
                    break;
                case SagaAction.PublishPaymentRefunded refunded:
                    _messages.PaymentRefunded(payment, refunded.Refunded, refunded.Reason);
                    break;
                case SagaAction.RaiseFailureAlert alert:
                    _alerts.SagaFailed(saga.Id, payment.Id.Value, alert.Cause);
                    break;
                default:
                    throw new InvalidOperationException($"Unhandled saga action {action}");
            }
        }
    }
}
