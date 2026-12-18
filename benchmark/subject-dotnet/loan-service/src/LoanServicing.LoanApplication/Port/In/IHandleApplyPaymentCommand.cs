using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.In;

/// <summary>
/// Handles the <c>ApplyPaymentToLoan</c> command that payments-service sends (ADR-0023): dedupe on the inbox, apply
/// the payment, then reply with an applied or a rejected message. A repeated <c>CommandId</c> does nothing.
/// Loan-service stays unaware of sagas: <c>SagaId</c> is only echoed back in the reply.
/// </summary>
public interface IHandleApplyPaymentCommand
{
    void Handle(Command command);

    sealed record Command(Guid CommandId, Guid SagaId, PaymentId PaymentId, LoanId LoanId, Money Amount);
}
