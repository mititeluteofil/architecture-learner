using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.Out;

/// <summary>
/// Sends replies to payments-service through the transactional outbox (ADR-0020), in the caller's transaction, so a
/// reply is sent if and only if the work it reports was committed.
/// </summary>
public interface ILoanReplyPublisher
{
    void Publish(LoanReply reply);

    abstract record LoanReply(Guid SagaId, Guid CommandId, PaymentId PaymentId, LoanId LoanId);

    sealed record PaymentAppliedToLoan(Guid SagaId, Guid CommandId, PaymentId PaymentId, LoanId LoanId, Money Applied, Money Excess)
        : LoanReply(SagaId, CommandId, PaymentId, LoanId);

    sealed record PaymentRejectedByLoan(Guid SagaId, Guid CommandId, PaymentId PaymentId, LoanId LoanId, Reason Reason)
        : LoanReply(SagaId, CommandId, PaymentId, LoanId);

    /// <summary>The reasons ADR-0023 allows.</summary>
    enum Reason { LoanClosed, CurrencyMismatch, NotFound }
}
