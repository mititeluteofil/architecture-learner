using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.Out;

/// <summary>Raises the alert for a saga that gave up.</summary>
public interface ISagaAlerts
{
    void SagaFailed(SagaId sagaId, PaymentId paymentId, string reason);
}
