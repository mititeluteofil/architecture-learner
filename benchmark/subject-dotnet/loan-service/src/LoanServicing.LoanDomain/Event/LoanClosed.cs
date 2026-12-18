using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanClosed : LoanEvent
{
    public LoanClosed(LoanId loanId, DateOnly on) : base(loanId)
    {
        On = on;
    }

    public DateOnly On { get; }

    public override T Match<T>(
        Func<LoanOriginated, T> loanOriginated,
        Func<LoanActivated, T> loanActivated,
        Func<PaymentApplied, T> paymentApplied,
        Func<LoanDelinquent, T> loanDelinquent,
        Func<LoanCured, T> loanCured,
        Func<LoanPaidInFull, T> loanPaidInFull,
        Func<LoanClosed, T> loanClosed) => loanClosed(this);

    public override string ToString() => "LoanClosed[loanId=" + LoanId + ", on=" + LoanState.Iso(On) + "]";
}
