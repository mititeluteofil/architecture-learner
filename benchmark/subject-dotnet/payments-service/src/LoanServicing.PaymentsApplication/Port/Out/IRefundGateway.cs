using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.Out;

/// <summary>Returns money to the payer. The refund id is the idempotency key towards the provider.</summary>
public interface IRefundGateway
{
    /// <summary>Returns normally if the money went back; throws if it did not.</summary>
    void Refund(Refund refund);
}
