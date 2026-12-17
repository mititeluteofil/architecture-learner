using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanActivated : LoanEvent
{
    public LoanActivated(LoanId loanId, DateOnly on) : base(loanId)
    {
        On = on;
    }

    public DateOnly On { get; }

    public override string ToString() => "LoanActivated[loanId=" + LoanId + ", on=" + LoanState.Iso(On) + "]";
}
