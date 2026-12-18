namespace LoanServicing.PaymentsService.Application.Port.In;

/// <summary>Issues the refunds the sagas asked for through the refund gateway; a failed one stays for the next run.</summary>
public interface IIssueRequestedRefunds
{
    /// <summary>Returns how many refunds were issued.</summary>
    int Issue();
}
