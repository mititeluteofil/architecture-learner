using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;

namespace LoanServicing.PaymentsService.Application.Service;

public sealed class TrackLoanService : ITrackLoan
{
    private readonly IInbox _inbox;
    private readonly ILoanViews _views;

    public TrackLoanService(IInbox inbox, ILoanViews views)
    {
        ArgumentNullException.ThrowIfNull(inbox);
        ArgumentNullException.ThrowIfNull(views);
        _inbox = inbox;
        _views = views;
    }

    public void Handle(Guid messageId, ITrackLoan.LoanChange change)
    {
        if (!_inbox.FirstDelivery(messageId))
        {
            return;
        }

        _views.Upsert(change.LoanId, change.State, change.Currency);
    }
}
