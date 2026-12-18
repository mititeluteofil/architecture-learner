using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Testing;

public sealed class InMemoryRefundRequests : IRefundRequests
{
    private readonly Dictionary<Guid, IRefundRequests.Refund> _requested = [];
    private readonly List<Guid> _requestedOrder = [];
    private readonly List<Guid> _issued = [];

    public void Request(Guid refundId, Guid paymentId, Guid sagaId, Money amount)
    {
        if (_requested.TryAdd(refundId, new IRefundRequests.Refund(refundId, paymentId, sagaId, amount, 0)))
        {
            _requestedOrder.Add(refundId);
        }
    }

    public IReadOnlyList<IRefundRequests.Refund> LockRequested(int limit) => Pending().Take(limit).ToList();

    public void MarkIssued(Guid refundId)
    {
        _requested.Remove(refundId);
        _requestedOrder.Remove(refundId);
        _issued.Add(refundId);
    }

    public void RecordFailure(Guid refundId)
    {
        var refund = _requested[refundId];
        _requested[refundId] = refund with { Attempts = refund.Attempts + 1 };
    }

    public IReadOnlyList<IRefundRequests.Refund> Pending() => _requestedOrder.Select(id => _requested[id]).ToList();

    public IReadOnlyList<Guid> Issued() => _issued.ToList();
}
