namespace LoanServicing.PaymentsService.Application.Port.In;

/// <summary>Resends the command of sagas whose reply is overdue, or fails them after the last resend (ADR-0023).</summary>
public interface ISweepTimedOutSagas
{
    /// <summary>Returns how many sagas were resent or failed.</summary>
    int Sweep();
}
