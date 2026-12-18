using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.Out;

public interface IPaymentRepository
{
    void Save(Payment payment);

    Payment? FindById(Guid id);
}
