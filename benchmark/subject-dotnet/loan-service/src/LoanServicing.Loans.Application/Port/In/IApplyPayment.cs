using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.In;

public interface IApplyPayment
{
    PaymentApplication Apply(Command command);

    sealed record Command(LoanId LoanId, PaymentId PaymentId, Money Amount);
}
