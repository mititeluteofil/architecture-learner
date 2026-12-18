using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Event;

namespace LoanServicing.Loans.Host.Adapter;

/// <summary>Logs events; real publishing arrives with the outbox in P5.</summary>
public sealed partial class LoggingLoanEventPublisher(ILogger<LoggingLoanEventPublisher> logger) : ILoanEventPublisher
{
    public void Publish(IReadOnlyList<LoanEvent> events)
    {
        foreach (var loanEvent in events)
        {
            LogEvent(loanEvent);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Loan event: {Event}")]
    private partial void LogEvent(LoanEvent @event);
}
