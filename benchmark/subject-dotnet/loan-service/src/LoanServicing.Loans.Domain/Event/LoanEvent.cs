using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Event;

/// <summary>Closed hierarchy: the private protected constructor keeps subtypes inside this assembly.</summary>
public abstract record LoanEvent
{
    private protected LoanEvent(LoanId loanId)
    {
        LoanId = loanId;
    }

    public LoanId LoanId { get; }
}

public sealed record LoanOriginated(LoanId LoanId, BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, DateOnly FirstDue)
    : LoanEvent(LoanId);

public sealed record LoanActivated(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);

public sealed record PaymentApplied(LoanId LoanId, PaymentId PaymentId, Money Applied, Money Excess, DateOnly On)
    : LoanEvent(LoanId);

public sealed record LoanDelinquent(LoanId LoanId, DateOnly On, int DaysPastDue) : LoanEvent(LoanId);

public sealed record LoanCured(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);

public sealed record LoanPaidInFull(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);

public sealed record LoanClosed(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);
