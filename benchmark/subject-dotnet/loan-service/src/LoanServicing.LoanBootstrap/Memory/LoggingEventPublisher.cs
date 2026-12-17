using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Event;

namespace LoanServicing.LoanBootstrap.Memory;

/// <summary>Logs events; the outbox and the broker arrive in P5.</summary>
public sealed partial class LoggingEventPublisher : ILoanEventPublisher
{
    private readonly ILogger<LoggingEventPublisher> _log;

    public LoggingEventPublisher(ILogger<LoggingEventPublisher> log)
    {
        _log = log;
    }

    public void Publish(IReadOnlyList<LoanEvent> events)
    {
        foreach (LoanEvent loanEvent in events)
        {
            LogEvent(loanEvent);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Loan event: {Event}")]
    private partial void LogEvent(LoanEvent @event);
}
