using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Error;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using static LoanServicing.PaymentsDomain.Saga.SagaState;

namespace LoanServicing.PaymentsApplication.Service;

internal sealed class GetPaymentService : IGetPayment
{
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;

    internal GetPaymentService(IPaymentRepository payments, ISagaRepository sagas)
    {
        _payments = payments;
        _sagas = sagas;
    }

    public IGetPayment.View Execute(PaymentId id)
    {
        Payment payment = _payments.FindById(id) ?? throw new PaymentNotFound("Payment " + id + " not found");
        Saga saga = _sagas.FindByPaymentId(id) ?? throw new PaymentNotFound("Payment " + id + " has no saga");
        return View(payment, saga.State);
    }

    internal static IGetPayment.View View(Payment payment, SagaState state)
    {
        IGetPayment.Status status = state switch
        {
            Received => IGetPayment.Status.RECEIVED,
            AwaitingLoan or Applied => IGetPayment.Status.AWAITING_LOAN,
            RefundPending => IGetPayment.Status.REFUND_PENDING,
            Completed => IGetPayment.Status.COMPLETED,
            Refunded => IGetPayment.Status.REFUNDED,
            Failed => IGetPayment.Status.FAILED,
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
        Money? refunded = status switch
        {
            IGetPayment.Status.COMPLETED => payment.Excess,
            IGetPayment.Status.REFUNDED => payment.Amount,
            _ => null,
        };
        return new IGetPayment.View(payment, status, refunded);
    }
}
