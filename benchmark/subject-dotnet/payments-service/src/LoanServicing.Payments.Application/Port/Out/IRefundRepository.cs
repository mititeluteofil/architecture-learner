using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.Out;

public interface IRefundRepository
{
    /// <summary>A refund with that id already exists: nothing happens (ids are derived from the saga id).</summary>
    void InsertIfAbsent(Refund refund);

    IReadOnlyList<Refund> FindPending(int limit);

    IReadOnlyList<Refund> FindForPayment(PaymentId paymentId);

    /// <summary>Marks a pending refund issued; false if it already was, so only one worker follows up.</summary>
    bool MarkIssued(RefundId id, DateTimeOffset at);

    void RecordFailure(RefundId id, string error);
}
