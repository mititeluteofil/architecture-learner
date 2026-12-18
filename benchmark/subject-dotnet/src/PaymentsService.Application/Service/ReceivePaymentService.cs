using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Application.Service;

/// <summary>
/// Step 1 of the saga: the payment and the saga are stored and the command goes to the outbox, in the caller's
/// transaction. The saga is created in <c>Received</c> and moves to <c>AwaitingLoan</c> in the same transaction.
/// </summary>
public sealed class ReceivePaymentService : IReceivePayment
{
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;
    private readonly SagaActions _actions;
    private readonly TimeProvider _clock;
    private readonly SagaPolicy _policy;

    public ReceivePaymentService(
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

    public IGetPayment.PaymentView Handle(IReceivePayment.Command command)
    {
        var payment = Payment.Receive(command.LoanId, command.Amount, command.ReceivedOn);
        _payments.Save(payment);
        var saga = PaymentAllocationSaga.Start(payment.Id.Value, payment.LoanId, payment.Amount);
        var transition = saga.Handle(new SagaInput.Start(Guid.NewGuid()), _clock.GetUtcNow(), _policy);
        _sagas.Save(saga);
        _actions.Execute(transition, saga, payment);
        return new IGetPayment.PaymentView(
            payment.Id.Value, payment.LoanId, payment.Amount, payment.ReceivedOn, saga.State);
    }
}
