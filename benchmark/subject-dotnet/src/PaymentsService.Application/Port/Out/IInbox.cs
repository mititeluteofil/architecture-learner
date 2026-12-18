namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>Consumer-side deduplication (ADR-0024); call it in the transaction of the work it guards.</summary>
public interface IInbox
{
    /// <summary>Records the message id; <c>false</c> means it was processed before.</summary>
    bool FirstDelivery(Guid messageId);
}
