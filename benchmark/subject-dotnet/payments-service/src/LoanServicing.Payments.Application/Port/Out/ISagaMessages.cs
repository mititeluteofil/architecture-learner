using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.Out;

/// <summary>Everything payments-service sends: the command to loan-service and its own events. Reliable via the outbox.</summary>
public interface ISagaMessages
{
    /// <summary>The command's message id is the command id, so a resend is deduplicated by the inbox of loan-service.</summary>
    void SendApplyPayment(ApplyPaymentToLoan command);

    void Publish(PaymentEvent paymentEvent);

    sealed record ApplyPaymentToLoan(
        SagaId SagaId, CommandId CommandId, PaymentId PaymentId, LoanId LoanId, Money Amount, DateOnly ReceivedOn);
}
