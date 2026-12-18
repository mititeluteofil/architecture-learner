using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;

namespace LoanServicing.PaymentsApplication.Port.Out;

/// <summary>Raised when a saga gives up (ADR-0023): the adapter logs it and increments the alert metric.</summary>
public interface ISagaAlerts
{
    void SagaFailed(SagaId saga, PaymentId payment, Step step, string reason);
}
