namespace LoanServicing.PaymentsDomain.Error;

public sealed class PaymentNotFound : DomainException
{
    public PaymentNotFound(string message) : base(message)
    {
    }

    public override string Code => "payment-not-found";

    public override T Match<T>(Func<InvalidPayment, T> invalidPayment, Func<PaymentNotFound, T> paymentNotFound) =>
        paymentNotFound(this);
}
