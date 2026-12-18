namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>Tells operators a saga needs a person (ADR-0023); the adapter turns it into a metric.</summary>
public interface ISagaAlerts
{
    void SagaFailed(Guid sagaId, Guid paymentId, string cause);
}
