using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Event;

public sealed record PaymentApplied : LoanEvent
{
    public PaymentApplied(LoanId loanId, PaymentId paymentId, Money applied, Money excess, DateOnly on) : base(loanId)
    {
        PaymentId = paymentId;
        Applied = applied;
        Excess = excess;
        On = on;
    }

    public PaymentId PaymentId { get; }

    public Money Applied { get; }

    public Money Excess { get; }

    public DateOnly On { get; }

    public override string ToString() =>
        "PaymentApplied[loanId=" + LoanId + ", paymentId=" + PaymentId + ", applied=" + Applied + ", excess=" + Excess
        + ", on=" + LoanState.Iso(On) + "]";
}
