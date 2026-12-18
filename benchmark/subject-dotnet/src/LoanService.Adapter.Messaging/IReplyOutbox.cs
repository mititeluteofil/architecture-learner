namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// Writes a reply into the outbox, for <c>loan.replies.v1</c> (ADR-0024: replies are reliable because they go
/// through the outbox). Must be called inside the transaction that handled the command.
/// </summary>
public interface IReplyOutbox
{
    /// <param name="loanId">The aggregate (and Kafka key).</param>
    /// <param name="type">E.g. <c>loan.PaymentAppliedToLoan.v1</c>.</param>
    /// <param name="dataJson">The envelope's <c>data</c>.</param>
    void Append(Guid loanId, string type, string dataJson);
}
