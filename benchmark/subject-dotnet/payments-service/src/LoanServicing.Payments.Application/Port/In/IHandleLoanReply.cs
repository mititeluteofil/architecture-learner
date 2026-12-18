using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.In;

/// <summary>Answer of loan-service to an ApplyPaymentToLoan command. Unknown sagas and repeated replies are ignored.</summary>
public interface IHandleLoanReply
{
    void Handle(Reply reply);

    /// <summary>Closed hierarchy: Applied or Rejected.</summary>
    abstract record Reply
    {
        private protected Reply(SagaId sagaId, CommandId commandId)
        {
            SagaId = sagaId;
            CommandId = commandId;
        }

        public SagaId SagaId { get; }

        public CommandId CommandId { get; }
    }

    sealed record Applied(SagaId SagaId, CommandId CommandId, Money AppliedAmount, Money Excess)
        : Reply(SagaId, CommandId);

    sealed record Rejected(SagaId SagaId, CommandId CommandId, RejectionReason Reason) : Reply(SagaId, CommandId);
}
