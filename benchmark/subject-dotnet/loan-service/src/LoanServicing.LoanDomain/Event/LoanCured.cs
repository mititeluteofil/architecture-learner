using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record LoanCured : LoanEvent
{
    public LoanCured(LoanId loanId, DateOnly on) : base(loanId)
    {
        On = on;
    }

    public DateOnly On { get; }

    public override string ToString() => "LoanCured[loanId=" + LoanId + ", on=" + LoanState.Iso(On) + "]";
}
