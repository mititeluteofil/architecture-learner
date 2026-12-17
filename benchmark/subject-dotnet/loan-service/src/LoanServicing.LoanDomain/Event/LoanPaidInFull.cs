using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanPaidInFull : LoanEvent
{
    public LoanPaidInFull(LoanId loanId, DateOnly on) : base(loanId)
    {
        On = on;
    }

    public DateOnly On { get; }

    public override string ToString() => "LoanPaidInFull[loanId=" + LoanId + ", on=" + LoanState.Iso(On) + "]";
}
