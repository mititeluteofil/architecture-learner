using LoanServicing.PaymentsService.Application.Port.Out;

namespace LoanServicing.PaymentsService.Application.Testing;

public sealed class RecordingSagaAlerts : ISagaAlerts
{
    public List<string> Causes { get; } = [];

    public void SagaFailed(Guid sagaId, Guid paymentId, string cause) => Causes.Add(cause);
}
