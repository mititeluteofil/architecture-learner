using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanDelinquent : LoanEvent
{
    public LoanDelinquent(LoanId loanId, DateOnly on, int daysPastDue) : base(loanId)
    {
        On = on;
        DaysPastDue = daysPastDue;
    }

    public DateOnly On { get; }

    public int DaysPastDue { get; }

    public override T Match<T>(
        Func<LoanOriginated, T> loanOriginated,
        Func<LoanActivated, T> loanActivated,
        Func<PaymentApplied, T> paymentApplied,
        Func<LoanDelinquent, T> loanDelinquent,
        Func<LoanCured, T> loanCured,
        Func<LoanPaidInFull, T> loanPaidInFull,
        Func<LoanClosed, T> loanClosed) => loanDelinquent(this);

    public override string ToString() =>
        "LoanDelinquent[loanId=" + LoanId + ", on=" + LoanState.Iso(On) + ", daysPastDue=" + DaysPastDue + "]";
}
