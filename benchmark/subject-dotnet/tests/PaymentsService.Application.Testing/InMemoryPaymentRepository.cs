using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Testing;

public sealed class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly Dictionary<Guid, Payment> _payments = [];
    private readonly Lock _lock = new();

    public void Save(Payment payment)
    {
        lock (_lock)
        {
            _payments[payment.Id.Value] = payment;
        }
    }

    public Payment? FindById(Guid id)
    {
        lock (_lock)
        {
            return _payments.GetValueOrDefault(id);
        }
    }

    public int Size
    {
        get
        {
            lock (_lock)
            {
                return _payments.Count;
            }
        }
    }
}
