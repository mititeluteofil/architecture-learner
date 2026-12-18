using System.Diagnostics;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Service;

/// <summary>
/// Feeds one input to a saga, stores the result and runs the effects, all in the caller's transaction: the saga row,
/// the refund row and the outbox rows commit together or not at all.
/// </summary>
internal sealed class SagaCoordinator(
    ISagaRepository sagas,
    IPaymentRepository payments,
    IRefundRepository refunds,
    ISagaMessages messages,
    ISagaAlerts alerts,
    TimeProvider clock,
    SagaPolicy policy)
{
    /// <summary>Returns the saga as stored afterwards (with its new version), or the same instance if the input was ignored.</summary>
    public PaymentAllocationSaga Apply(PaymentAllocationSaga saga, SagaInput input)
    {
        var transition = saga.Handle(input, policy);
        if (!transition.Changed)
        {
            return saga;
        }

        var next = transition.Saga;
        sagas.Update(next);
        foreach (var effect in transition.Effects)
        {
            Run(next, effect);
        }

        return next.WithVersion(next.Version + 1);
    }

    public DateTimeOffset Now() => clock.GetUtcNow();

    private void Run(PaymentAllocationSaga saga, SagaEffect effect)
    {
        var today = clock.Today();
        switch (effect)
        {
            case SagaEffect.SendCommand:
                var payment = payments.FindById(saga.PaymentId)
                    ?? throw new PaymentNotFound(saga.PaymentId.ToString());
                messages.SendApplyPayment(new ISagaMessages.ApplyPaymentToLoan(
                    saga.Id, saga.CommandId, saga.PaymentId, saga.LoanId, saga.Amount, payment.ReceivedOn));
                break;
            case SagaEffect.RequestRefund request:
                refunds.InsertIfAbsent(
                    Refund.Pending(saga.PaymentId, saga.Id, request.Amount, request.Cause, clock.GetUtcNow()));
                break;
            case SagaEffect.PublishCompleted done:
                messages.Publish(new PaymentCompleted(
                    saga.PaymentId, saga.LoanId, saga.Amount, done.Applied, done.Refunded, today));
                break;
            case SagaEffect.PublishRefunded done:
                messages.Publish(new PaymentRefunded(saga.PaymentId, saga.LoanId, done.Refunded, done.Reason, today));
                break;
            case SagaEffect.GiveUp giveUp:
                alerts.SagaFailed(saga.Id, saga.PaymentId, giveUp.Reason);
                messages.Publish(new PaymentFailed(saga.PaymentId, saga.LoanId, giveUp.Reason, today));
                break;
            default:
                throw new UnreachableException();
        }
    }
}
