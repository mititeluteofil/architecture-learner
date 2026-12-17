using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.In;

public interface IApplyPayment
{
    PaymentApplication Execute(Command command);

    sealed record Command(LoanId LoanId, PaymentId PaymentId, Money Amount)
    {
        public override string ToString() => "Command[loanId=" + LoanId + ", paymentId=" + PaymentId + ", amount=" + Amount + "]";
    }
}
