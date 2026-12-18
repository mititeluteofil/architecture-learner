using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.In;

public interface IOriginateLoan
{
    Loan Execute(Command command);

    sealed record Command(BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, DateOnly FirstDue)
    {
        public override string ToString() => "Command[borrower=" + Borrower + ", principal=" + Principal + ", rate=" + Rate + ", term=" + Term + ", firstDue=" + FirstDue.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "]";
    }
}
