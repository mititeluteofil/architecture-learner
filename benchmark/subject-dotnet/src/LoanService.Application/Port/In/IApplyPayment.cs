using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Port.In;

public interface IApplyPayment
{
    PaymentApplication Handle(Command command);

    sealed record Command(LoanId LoanId, PaymentId PaymentId, Money Amount, DateOnly On);
}
