using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Event;

namespace LoanServicing.LoanApplication.Tests.Testing;

public sealed class RecordingEventPublisher : ILoanEventPublisher
{
    private readonly List<LoanEvent> _published = [];

    public IReadOnlyList<LoanEvent> Published => Array.AsReadOnly(_published.ToArray());

    public void Publish(IReadOnlyList<LoanEvent> events) => _published.AddRange(events);
}
