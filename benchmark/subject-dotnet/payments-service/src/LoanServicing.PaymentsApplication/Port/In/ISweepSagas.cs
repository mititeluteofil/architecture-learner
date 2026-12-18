namespace LoanServicing.PaymentsApplication.Port.In;

/// <summary>
/// The saga sweeper (ADR-0023): every saga that has waited for the loan past its deadline gets a resend with the same
/// commandId, or fails after the last resend. Each saga is handled in its own transaction.
/// </summary>
public interface ISweepSagas
{
    /// <summary>Returns how many sagas were handled.</summary>
    int Sweep();
}
