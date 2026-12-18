using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Event;

namespace LoanServicing.Loans.Application.Tests.Fixture;

public sealed class RecordingLoanEventPublisher : ILoanEventPublisher
{
    private readonly List<LoanEvent> _published = [];

    public void Publish(IReadOnlyList<LoanEvent> events) => _published.AddRange(events);

    public IReadOnlyList<LoanEvent> Published => _published.ToArray();
}
