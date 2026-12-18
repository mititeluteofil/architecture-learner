using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.Out;

public interface IPaymentRepository
{
    Payment? FindById(PaymentId id);

    /// <summary>Inserts or updates.</summary>
    void Save(Payment payment);
}
