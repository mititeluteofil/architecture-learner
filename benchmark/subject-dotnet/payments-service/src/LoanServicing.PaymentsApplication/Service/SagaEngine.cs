using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.Logging;
using static LoanServicing.PaymentsApplication.Port.Out.IPaymentMessagePublisher;

namespace LoanServicing.PaymentsApplication.Service;

/// <summary>
/// Runs one input through the saga and does what it asks, inside the caller's transaction: the saga's new state,
/// the payment's new facts, the refund and the outbox messages are written together or not at all (ADR-0020).
/// </summary>
internal sealed class SagaEngine
{
    private readonly ISagaRepository _sagas;
    private readonly IPaymentRepository _payments;
    private readonly IRefundRepository _refunds;
    private readonly IPaymentMessagePublisher _publisher;
    private readonly ISagaAlerts _alerts;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    internal SagaEngine(ISagaRepository sagas, IPaymentRepository payments, IRefundRepository refunds,
        IPaymentMessagePublisher publisher, ISagaAlerts alerts, TimeProvider clock, ILogger log)
    {
        _sagas = sagas;
        _payments = payments;
        _refunds = refunds;
        _publisher = publisher;
        _alerts = alerts;
        _clock = clock;
        _log = log;
    }

    /// <summary>Returns the saga as stored afterwards; an input that does not apply writes nothing.</summary>
    internal Saga Run(Saga saga, Payment payment, SagaInput input)
    {
        Transition transition = PaymentAllocationSaga.Handle(saga.State, input);
        if (transition.IsIgnored)
        {
            foreach (SagaEffect effect in transition.Effects)
            {
                if (effect is SagaEffect.Ignored ignored)
                {
                    _log.LogInformation("Saga {SagaId} of payment {PaymentId} ignored: {Reason}", saga.Id, saga.PaymentId, ignored.Reason);
                }
            }

            return saga;
        }

        Payment current = payment;
        foreach (SagaEffect effect in transition.Effects)
        {
            current = Perform(effect, saga, current);
        }

        TimeSpan? dueIn = PaymentAllocationSaga.DueIn(transition.Next);
        DateTimeOffset? deadline = dueIn is null ? null : _clock.GetUtcNow() + dueIn.Value;
        Saga next = saga.MoveTo(transition.Next, deadline);
        _sagas.Update(next);
        return new Saga(next.Id, next.PaymentId, next.State, next.Deadline, next.Version + 1);
    }

    private Payment Perform(SagaEffect effect, Saga saga, Payment payment)
    {
        switch (effect)
        {
            case SagaEffect.SendApplyCommand:
                _publisher.Publish(new ApplyPaymentToLoan(saga.Id,
                    PaymentAllocationSaga.CommandId(saga.Id, Step.APPLY_TO_LOAN), payment.Id, payment.LoanId,
                    payment.Amount, payment.ReceivedOn));
                break;
            case SagaEffect.RecordApplication record:
                Payment applied = payment.WithApplication(record.AppliedAmount, record.Excess);
                _payments.Save(applied);
                return applied;
            case SagaEffect.RecordRejection record:
                Payment rejected = payment.WithRejection(record.Reason);
                _payments.Save(rejected);
                return rejected;
            case SagaEffect.RequestRefund request:
                Refund refund = Refund.Request(payment.Id, payment.RefundAmount(request.Reason), request.Reason);
                _refunds.Save(refund);
                _publisher.Publish(new RefundRequested(refund.Id, saga.Id, payment.Id, payment.LoanId, refund.Amount, refund.Reason));
                break;
            case SagaEffect.PublishCompleted:
                _publisher.Publish(new PaymentCompleted(payment.Id, saga.Id, payment.LoanId, payment.Amount,
                    payment.Applied ?? payment.Amount, payment.Excess ?? Money.Zero(payment.Amount.Currency)));
                break;
            case SagaEffect.PublishRefunded:
                _publisher.Publish(new PaymentRefunded(payment.Id, saga.Id, payment.LoanId, payment.Amount, payment.Rejection));
                break;
            case SagaEffect.RaiseAlert alert:
                _alerts.SagaFailed(saga.Id, payment.Id, alert.Step, alert.Reason);
                break;
            case SagaEffect.Ignored ignored:
                _log.LogInformation("Ignored: {Reason}", ignored.Reason);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(effect));
        }

        return payment;
    }
}
