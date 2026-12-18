using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.Out;

public interface IRefundRepository
{
    Refund? FindByPayment(PaymentId paymentId);

    /// <summary>Inserts or updates.</summary>
    void Save(Refund refund);
}
