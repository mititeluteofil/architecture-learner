using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.In;

public interface IOriginateLoan
{
    LoanId Originate(Command command);

    sealed record Command(BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, DateOnly FirstDue);
}
