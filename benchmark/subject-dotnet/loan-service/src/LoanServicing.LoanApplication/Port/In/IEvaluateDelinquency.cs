using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.In;

public interface IEvaluateDelinquency
{
    Loan Execute(Command command);

    sealed record Command(LoanId LoanId)
    {
        public override string ToString() => "Command[loanId=" + LoanId + "]";
    }
}
