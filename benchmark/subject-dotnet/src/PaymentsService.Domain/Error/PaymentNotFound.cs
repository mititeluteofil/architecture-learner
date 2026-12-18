namespace LoanServicing.PaymentsService.Domain.Error;

/// <summary>No payment exists for the given id.</summary>
public sealed class PaymentNotFound : PaymentsException
{
    public const string ErrorCode = "payment-not-found";

    public Guid PaymentId { get; }

    public PaymentNotFound(Guid paymentId) : base($"Payment not found: {paymentId}")
    {
        PaymentId = paymentId;
    }

    public override string Code => ErrorCode;
}
