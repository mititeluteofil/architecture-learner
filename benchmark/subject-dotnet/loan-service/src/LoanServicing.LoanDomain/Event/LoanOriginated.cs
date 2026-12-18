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

    public override T Match<T>(
        Func<LoanOriginated, T> loanOriginated,
        Func<LoanActivated, T> loanActivated,
        Func<PaymentApplied, T> paymentApplied,
        Func<LoanDelinquent, T> loanDelinquent,
        Func<LoanCured, T> loanCured,
        Func<LoanPaidInFull, T> loanPaidInFull,
        Func<LoanClosed, T> loanClosed) => loanOriginated(this);

    public override string ToString() =>
        "LoanOriginated[loanId=" + LoanId + ", borrower=" + Borrower + ", principal=" + Principal + ", rate=" + Rate
        + ", term=" + Term + ", firstDue=" + LoanState.Iso(FirstDue) + "]";
}
