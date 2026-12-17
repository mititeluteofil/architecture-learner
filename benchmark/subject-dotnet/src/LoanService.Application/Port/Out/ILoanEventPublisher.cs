using LoanServicing.LoanService.Domain.Event;

namespace LoanServicing.LoanService.Application.Port.Out;

public interface ILoanEventPublisher
{
    void Publish(IReadOnlyList<LoanEvent> events);
}
