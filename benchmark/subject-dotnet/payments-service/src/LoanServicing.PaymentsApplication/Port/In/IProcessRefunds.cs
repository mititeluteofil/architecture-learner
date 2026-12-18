namespace LoanServicing.PaymentsApplication.Port.In;

/// <summary>Makes the refunds that are due, each in its own transaction, and feeds the outcome to the saga.</summary>
public interface IProcessRefunds
{
    /// <summary>Returns how many refunds were attempted.</summary>
    int Process();
}
