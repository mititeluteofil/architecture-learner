using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsApplication.Service;

internal sealed class HandleLoanEventService : IHandleLoanEvent
{
    private readonly IInbox _inbox;
    private readonly ILoanViews _views;
    private readonly ILogger _log;

    internal HandleLoanEventService(IInbox inbox, ILoanViews views, ILogger log)
    {
        _inbox = inbox;
        _views = views;
        _log = log;
    }

    public void Handle(IHandleLoanEvent.Command command)
    {
        if (!_inbox.FirstTime(command.MessageId))
        {
            return;
        }

        if (!_views.Upsert(command.LoanId, command.Currency, command.State))
        {
            _log.LogInformation("Loan {LoanId} is not in loan_view yet (its LoanOriginated was not seen); {State} not cached",
                command.LoanId, command.State);
        }
    }
}
