using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Testing;

/// <summary>Issues nothing; remembers what it was asked and can be told to fail.</summary>
public sealed class FakeRefundGateway : IRefundGateway
{
    public List<Guid> Issued { get; } = [];

    public Exception? Failure { get; set; }

    public void Issue(Guid refundId, Guid paymentId, Money amount)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Issued.Add(refundId);
    }
}
