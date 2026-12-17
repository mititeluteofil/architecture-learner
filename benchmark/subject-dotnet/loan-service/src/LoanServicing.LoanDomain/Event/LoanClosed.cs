using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanClosed : LoanEvent
{
    public LoanClosed(LoanId loanId, DateOnly on) : base(loanId)
    {
        On = on;
    }

    public DateOnly On { get; }

    public override string ToString() => "LoanClosed[loanId=" + LoanId + ", on=" + LoanState.Iso(On) + "]";
}
