using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanOriginated : LoanEvent
{
    public LoanOriginated(LoanId loanId, BorrowerId borrower, Money principal, InterestRate rate, Term term, DateOnly firstDue)
        : base(loanId)
    {
        Borrower = borrower;
        Principal = principal;
        Rate = rate;
        Term = term;
        FirstDue = firstDue;
    }

    public BorrowerId Borrower { get; }

    public Money Principal { get; }

    public InterestRate Rate { get; }

    public Term Term { get; }

    public DateOnly FirstDue { get; }

    public override string ToString() =>
        "LoanOriginated[loanId=" + LoanId + ", borrower=" + Borrower + ", principal=" + Principal + ", rate=" + Rate
        + ", term=" + Term + ", firstDue=" + LoanState.Iso(FirstDue) + "]";
}
