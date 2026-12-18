namespace LoanServicing.PaymentsDomain.Error;

public sealed class InvalidPayment : DomainException
{
    public InvalidPayment(string message) : base(message)
    {
    }

    public override string Code => "invalid-payment";

    public override T Match<T>(Func<InvalidPayment, T> invalidPayment, Func<PaymentNotFound, T> paymentNotFound) =>
        invalidPayment(this);
}
