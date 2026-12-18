using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Error;

namespace LoanServicing.PaymentsService.Application.Service;

public sealed class GetPaymentService : IGetPayment
{
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;

    public GetPaymentService(IPaymentRepository payments, ISagaRepository sagas)
    {
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(sagas);
        _payments = payments;
        _sagas = sagas;
    }

    public IGetPayment.PaymentView Handle(IGetPayment.Query query)
    {
        var payment = _payments.FindById(query.PaymentId) ?? throw new PaymentNotFound(query.PaymentId);
        var saga = _sagas.FindByPaymentId(query.PaymentId) ?? throw new PaymentNotFound(query.PaymentId);
        return new IGetPayment.PaymentView(
            payment.Id.Value, payment.LoanId, payment.Amount, payment.ReceivedOn, saga.State);
    }
}
