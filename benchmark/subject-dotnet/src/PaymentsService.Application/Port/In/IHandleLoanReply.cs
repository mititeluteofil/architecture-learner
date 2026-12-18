using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.In;

/// <summary>A reply from loan-service on <c>loan.replies.v1</c>. <c>messageId</c> is the envelope id, for the inbox.</summary>
public interface IHandleLoanReply
{
    void Handle(Guid messageId, Reply reply);

    abstract record Reply
    {
        private Reply()
        {
        }

        public abstract Guid SagaId { get; }

        public abstract Guid CommandId { get; }

        public sealed record Applied(Guid CommandId, Guid SagaId, Guid PaymentId, Money AppliedAmount, Money Excess)
            : Reply
        {
            public override Guid SagaId { get; } = SagaId;

            public override Guid CommandId { get; } = CommandId;
        }

        public sealed record Rejected(Guid CommandId, Guid SagaId, Guid PaymentId, RejectionReason Reason) : Reply
        {
            public override Guid SagaId { get; } = SagaId;

            public override Guid CommandId { get; } = CommandId;
        }
    }
}
