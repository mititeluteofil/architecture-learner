using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.Out;

/// <summary>Sends commands and events through the transactional outbox, in the caller's transaction (ADR-0020).</summary>
public interface IPaymentMessagePublisher
{
    void Publish(PaymentMessage message);

    abstract record PaymentMessage(LoanId LoanId);

    /// <summary>Command to loan-service on <c>loan.commands.v1</c>. A resend repeats <c>CommandId</c>.</summary>
    sealed record ApplyPaymentToLoan(SagaId SagaId, Guid CommandId, PaymentId PaymentId, LoanId LoanId, Money Amount, DateOnly ReceivedOn)
        : PaymentMessage(LoanId);

    sealed record RefundRequested(RefundId RefundId, SagaId SagaId, PaymentId PaymentId, LoanId LoanId, Money Amount, RefundReason Reason)
        : PaymentMessage(LoanId);

    sealed record PaymentCompleted(PaymentId PaymentId, SagaId SagaId, LoanId LoanId, Money Amount, Money Applied, Money Refunded)
        : PaymentMessage(LoanId);

    sealed record PaymentRefunded(PaymentId PaymentId, SagaId SagaId, LoanId LoanId, Money Amount, RejectionReason? Reason)
        : PaymentMessage(LoanId);
}
