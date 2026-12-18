using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Event;

namespace LoanServicing.LoanService.Application.Testing;

public sealed class RecordingLoanEventPublisher : ILoanEventPublisher
{
    private readonly List<LoanEvent> _published = [];

    public void Publish(IReadOnlyList<LoanEvent> events) => _published.AddRange(events);

    public IReadOnlyList<LoanEvent> Published => _published.ToArray();
}
