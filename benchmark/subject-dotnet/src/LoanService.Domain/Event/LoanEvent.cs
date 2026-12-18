using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Event;

/// <summary>
/// Something that happened to a loan (ADR-0011). Recorded by the aggregate, pulled by the
/// application. Closed to the seven events in this assembly as far as C# allows.
/// </summary>
public abstract record LoanEvent
{
    private protected LoanEvent(LoanId loanId)
    {
        LoanId = loanId;
    }

    public LoanId LoanId { get; }
}

public sealed record LoanOriginated(LoanId LoanId, BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term)
    : LoanEvent(LoanId);

public sealed record LoanActivated(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);

public sealed record PaymentApplied(LoanId LoanId, PaymentId PaymentId, Money Applied, Money Excess, DateOnly On)
    : LoanEvent(LoanId);

public sealed record LoanDelinquent(LoanId LoanId, int DaysPastDue, DateOnly On) : LoanEvent(LoanId);

public sealed record LoanCured(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);

public sealed record LoanPaidInFull(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);

public sealed record LoanClosed(LoanId LoanId, DateOnly On) : LoanEvent(LoanId);
