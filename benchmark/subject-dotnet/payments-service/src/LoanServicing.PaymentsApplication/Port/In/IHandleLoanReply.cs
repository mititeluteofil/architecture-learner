using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.In;

/// <summary>
/// Handles a reply on <c>loan.replies.v1</c>: inbox, then the saga's next step. <c>MessageId</c> is the envelope id
/// (the inbox key); <c>CommandId</c> says which command the loan answers. Duplicates and late replies change nothing.
/// </summary>
public interface IHandleLoanReply
{
    void Handle(Reply reply);

    abstract record Reply(Guid MessageId, Guid SagaId, Guid CommandId);

    sealed record Applied(Guid MessageId, Guid SagaId, Guid CommandId, Money AppliedAmount, Money Excess)
        : Reply(MessageId, SagaId, CommandId);

    sealed record Rejected(Guid MessageId, Guid SagaId, Guid CommandId, RejectionReason Reason)
        : Reply(MessageId, SagaId, CommandId);
}
