using LoanServicing.Loans.Domain.Event;

namespace LoanServicing.Loans.Application.Port.Out;

public interface ILoanEventPublisher
{
    void Publish(IReadOnlyList<LoanEvent> events);
}
