namespace LoanServicing.Payments.Application.Port.In;

/// <summary>The refund worker's job: sends pending refunds back through the refund gateway.</summary>
public interface IIssueRefunds
{
    /// <summary>Returns how many refunds were issued.</summary>
    int IssuePending();
}
