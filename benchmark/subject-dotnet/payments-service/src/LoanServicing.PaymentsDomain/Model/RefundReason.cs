namespace LoanServicing.PaymentsDomain.Model;

/// <summary>What a refund compensates: the excess of an overpayment, or the whole payment after a rejection. Names are the wire values.</summary>
public enum RefundReason
{
    EXCESS,
    REJECTED,
}
