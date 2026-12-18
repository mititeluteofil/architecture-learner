using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>The <c>refunds</c> table: the saga's <c>RequestRefund</c> action, and the worker's queue.</summary>
public interface IRefundRequests
{
    /// <summary>A refund waiting for the gateway.</summary>
    sealed record Refund(Guid Id, Guid PaymentId, Guid SagaId, Money Amount, int Attempts);

    /// <summary>Records a refund as REQUESTED; asking twice for the same id changes nothing.</summary>
    void Request(Guid refundId, Guid paymentId, Guid sagaId, Money amount);

    /// <summary>Locks REQUESTED refunds, oldest first, skipping those another worker holds.</summary>
    IReadOnlyList<Refund> LockRequested(int limit);

    void MarkIssued(Guid refundId);

    /// <summary>Counts a failed attempt; the refund stays REQUESTED.</summary>
    void RecordFailure(Guid refundId);
}
