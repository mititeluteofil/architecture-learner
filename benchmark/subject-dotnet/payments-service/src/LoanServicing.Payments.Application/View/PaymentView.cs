using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.View;

/// <summary>A payment with where its saga stands and the refunds made for it.</summary>
public sealed record PaymentView
{
    public PaymentView(Payment payment, PaymentAllocationSaga saga, IReadOnlyList<Refund> refunds)
    {
        Payment = payment;
        Saga = saga;
        Refunds = refunds.ToArray();
    }

    public Payment Payment { get; }

    public PaymentAllocationSaga Saga { get; }

    public IReadOnlyList<Refund> Refunds { get; }
}
