using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.Out;

public interface IPaymentRepository
{
    /// <summary>Throws DuplicateIdempotencyKey if another request got there first with the same key.</summary>
    void Insert(Payment payment);

    Payment? FindById(PaymentId id);

    Payment? FindByIdempotencyKey(string key);
}
