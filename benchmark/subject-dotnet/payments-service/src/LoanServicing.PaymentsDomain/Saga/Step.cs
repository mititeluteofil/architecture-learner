namespace LoanServicing.PaymentsDomain.Saga;

/// <summary>The saga's current step; it is stored in <c>payment_sagas.step</c> and names the command it sends. Names are the stored values.</summary>
public enum Step
{
    APPLY_TO_LOAN,
    REFUND_EXCESS,
    REFUND_FULL,
    DONE,
}
