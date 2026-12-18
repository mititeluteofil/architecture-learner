using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Error;

namespace LoanServicing.Payments.Application.Service;

public sealed class GetPaymentService(IPaymentRepository payments, ISagaRepository sagas, IRefundRepository refunds)
    : IGetPayment
{
    public PaymentView Get(IGetPayment.Query query)
    {
        var payment = payments.FindById(query.Id) ?? throw new PaymentNotFound(query.Id.ToString());
        var saga = sagas.FindByPaymentId(payment.Id) ?? throw new PaymentNotFound(query.Id.ToString());
        return new PaymentView(payment, saga, refunds.FindForPayment(payment.Id));
    }
}
