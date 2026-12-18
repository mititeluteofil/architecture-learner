using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Application.Service;

/// <summary>ADR-0023: resend the same command (same <c>commandId</c>) when no reply came in time; fail after the last resend.</summary>
public sealed class SweepTimedOutSagasService : ISweepTimedOutSagas
{
    public const int Batch = 50;

    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;
    private readonly SagaActions _actions;
    private readonly TimeProvider _clock;
    private readonly SagaPolicy _policy;

    public SweepTimedOutSagasService(
        IPaymentRepository payments,
        ISagaRepository sagas,
        IPaymentMessages messages,
        IRefundRequests refunds,
        ISagaAlerts alerts,
        TimeProvider clock,
        SagaPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(sagas);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(policy);
        _payments = payments;
        _sagas = sagas;
        _actions = new SagaActions(messages, refunds, alerts);
        _clock = clock;
        _policy = policy;
    }

    public int Sweep()
    {
        var now = _clock.GetUtcNow();
        var handled = 0;
        foreach (var saga in _sagas.LockTimedOut(now, Batch))
        {
            var transition = saga.Handle(new SagaInput.TimedOut(), now, _policy);
            if (!transition.Changed)
            {
                continue;
            }

            var payment = _payments.FindById(saga.PaymentId)
                ?? throw new InvalidOperationException($"Saga {saga.Id} has no payment");
            _sagas.Save(saga);
            _actions.Execute(transition, saga, payment);
            handled++;
        }

        return handled;
    }
}
