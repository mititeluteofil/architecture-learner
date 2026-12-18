using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.In;

public interface IGetPayment
{
    PaymentView Get(Query query);

    sealed record Query(PaymentId Id);
}
