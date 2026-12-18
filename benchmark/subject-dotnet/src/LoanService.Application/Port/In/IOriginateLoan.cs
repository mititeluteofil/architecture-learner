using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Port.In;

public interface IOriginateLoan
{
    Loan Handle(Command command);

    sealed record Command(BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, DateOnly FirstDue);
}
