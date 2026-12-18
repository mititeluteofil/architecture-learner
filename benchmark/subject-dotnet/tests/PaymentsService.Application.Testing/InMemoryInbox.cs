using LoanServicing.PaymentsService.Application.Port.Out;

namespace LoanServicing.PaymentsService.Application.Testing;

public sealed class InMemoryInbox : IInbox
{
    private readonly HashSet<Guid> _seen = [];

    public bool FirstDelivery(Guid messageId) => _seen.Add(messageId);

    public int Size => _seen.Count;
}
