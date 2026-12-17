using LoanServicing.LoanDomain.Event;

namespace LoanServicing.LoanApplication.Port.Out;

public interface ILoanEventPublisher
{
    void Publish(IReadOnlyList<LoanEvent> events);
}
